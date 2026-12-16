using System.Globalization;
using System.Text;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Members;

// SPEC 8: Import tài khoản đoàn viên (300.000 dòng) — upload, chạy nền theo lô, tiến độ, file lỗi

public static class MemberImportColumns
{
    public const string FullName = "Họ tên*";
    public const string Phone = "Số điện thoại*";
    public const string Email = "Email";
    public const string IdCard = "CCCD";
    public const string DateOfBirth = "Ngày sinh";
    public const string Gender = "Giới tính";
    public const string Union = "Mã đơn vị công đoàn*";
    public const string Province = "Mã tỉnh";
    public const string Ward = "Mã xã";
    public const string MemberCode = "Mã đoàn viên";
    public const string Ethnicity = "Dân tộc";
    public const int FirstDataRow = 3;
    public const int MaxRows = 400_000;
    public const int MaxFileBytes = 80 * 1024 * 1024;

    public static readonly string[] All = [FullName, Phone, Email, IdCard, DateOfBirth, Gender, Union, Province, Ward, MemberCode, Ethnicity];

    /// <summary>"Họ tên*", "họ tên", " HỌ TÊN " are the same column.</summary>
    public static string Key(string header) => header.Replace("*", "").Trim().ToLowerInvariant();
}

/// <summary>One valid row, normalised and ready to insert (the CCCD already encrypted and blind-indexed).</summary>
public sealed record MemberImportRecord(int Row, string FullName, string Phone, string? Email, Gender? Gender, DateOnly? DateOfBirth, Guid UnionId,
    string? ProvinceCode, string? WardCode, string? MemberCode, string? Ethnicity, string? IdCardCipher, string? IdCardHash);

public sealed record MemberImportRowError(int Row, string Message, string RowText);

/// <summary>Reads the file (CSV or .xlsx) and checks every row against the formats, the union tree, the divisions and the other rows.</summary>
public sealed class MemberImportReader(IProductSheets sheets, IDataEncryptor encryptor)
{
    public sealed record Lookups(IReadOnlyDictionary<string, (Guid Id, string? Province)> Unions, IReadOnlySet<string> Provinces,
        IReadOnlyDictionary<string, string?> Wards);

    public IReadOnlyList<SheetRow> Rows(byte[] file, string fileName)
    {
        if (fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) return Csv(file);
        var content = sheets.Read(file, MemberImportColumns.FirstDataRow);
        // Header names of the sheet may differ in "*" and case: key the cells like the CSV
        return content.Rows.Select(r => new SheetRow(r.Row, r.Cells.ToDictionary(c => MemberImportColumns.Key(c.Key), c => c.Value))).ToList();
    }

    /// <summary>RFC 4180 CSV, UTF-8 (BOM optional), comma or semicolon (Excel "CSV UTF-8" in Vietnamese locale); header in the first line.</summary>
    public static IReadOnlyList<SheetRow> Csv(byte[] file)
    {
        var text = Encoding.UTF8.GetString(file).TrimStart('﻿');
        var firstLine = text.Split('\n', 2)[0];
        var separator = firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',') ? ';' : ',';
        var records = new List<List<string>>();
        var field = new StringBuilder();
        var record = new List<string>();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == separator) { record.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                record.Add(field.ToString());
                field.Clear();
                records.Add(record);
                record = [];
            }
            else field.Append(c);
        }
        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }
        if (records.Count == 0) throw new BusinessRuleException("Tệp rỗng.");
        var headers = records[0].Select(MemberImportColumns.Key).ToList();
        var rows = new List<SheetRow>(records.Count);
        for (var r = 1; r < records.Count; r++)
        {
            var values = records[r];
            if (values.All(string.IsNullOrWhiteSpace)) continue;
            var cells = new Dictionary<string, string>();
            for (var c = 0; c < headers.Count && c < values.Count; c++)
                if (!string.IsNullOrWhiteSpace(values[c])) cells[headers[c]] = values[c].Trim();
            rows.Add(new SheetRow(r + 1, cells));
        }
        return rows;
    }

    private static readonly string[] DateFormats = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "yyyy-MM-dd HH:mm:ss", "M/d/yyyy h:mm:ss tt"];

    /// <summary>
    /// Validates the rows in file order. A phone / email / CCCD / member code already met on an earlier row is an error
    /// ("trùng trong tệp"); duplicates against the database are found by the importer, batch by batch.
    /// </summary>
    public (List<MemberImportRecord> Valid, List<MemberImportRowError> Errors) Validate(IReadOnlyList<SheetRow> rows, Lookups lookups)
    {
        var valid = new List<MemberImportRecord>(rows.Count);
        var errors = new List<MemberImportRowError>();
        var phones = new Dictionary<string, int>();
        var emails = new Dictionary<string, int>();
        var cards = new Dictionary<string, int>();
        var codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            string? Cell(string column) => row.Cells.GetValueOrDefault(MemberImportColumns.Key(column)) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
            var problems = new List<string>();
            var name = Cell(MemberImportColumns.FullName);
            if (name is null || name.Length > 100) problems.Add("Họ tên bắt buộc, tối đa 100 ký tự");
            var phone = Identifiers.NormalisePhone(Cell(MemberImportColumns.Phone));
            if (phone is null) problems.Add("Số điện thoại không hợp lệ");
            else if (phones.TryGetValue(phone, out var p)) problems.Add($"Số điện thoại trùng dòng {p}");
            var rawEmail = Cell(MemberImportColumns.Email);
            var email = Identifiers.NormaliseEmail(rawEmail);
            if (rawEmail is not null && email is null) problems.Add("Email không hợp lệ");
            else if (email is not null && emails.TryGetValue(email, out var e)) problems.Add($"Email trùng dòng {e}");
            var card = Cell(MemberImportColumns.IdCard)?.Replace(" ", "");
            if (card is not null && !(card.Length == 12 && card.All(char.IsAsciiDigit))) problems.Add("CCCD gồm 12 chữ số");
            else if (card is not null && cards.TryGetValue(card, out var k)) problems.Add($"CCCD trùng dòng {k}");
            DateOnly? dob = null;
            if (Cell(MemberImportColumns.DateOfBirth) is { } d)
            {
                if (DateTime.TryParseExact(d, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                {
                    var parsed = DateOnly.FromDateTime(dt);
                    if (parsed.Year < 1900 || parsed > DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-14)) problems.Add("Ngày sinh không hợp lệ");
                    else dob = parsed;
                }
                else problems.Add("Ngày sinh không đúng dạng dd/MM/yyyy");
            }
            Gender? gender = Cell(MemberImportColumns.Gender)?.ToLowerInvariant() switch
            {
                null => null,
                "nam" or "male" or "m" => Gender.Male,
                "nữ" or "nu" or "female" or "f" => Gender.Female,
                _ => Gender.Other,
            };
            Guid unionId = default;
            string? unionProvince = null;
            var unionCode = Cell(MemberImportColumns.Union)?.ToUpperInvariant();
            if (unionCode is null) problems.Add("Thiếu mã đơn vị công đoàn");
            else if (!lookups.Unions.TryGetValue(unionCode, out var union)) problems.Add($"Không có đơn vị công đoàn mã {unionCode}");
            else (unionId, unionProvince) = union;
            var province = Cell(MemberImportColumns.Province) ?? unionProvince;
            if (province is not null && !lookups.Provinces.Contains(province)) problems.Add($"Không có tỉnh mã {province}");
            var ward = Cell(MemberImportColumns.Ward);
            if (ward is not null)
            {
                if (!lookups.Wards.TryGetValue(ward, out var parent)) problems.Add($"Không có xã mã {ward}");
                else if (province is not null && parent != province) problems.Add("Xã không thuộc tỉnh đã chọn");
                else province ??= parent;
            }
            var code = Cell(MemberImportColumns.MemberCode)?.ToUpperInvariant();
            if (code is { Length: > 30 }) problems.Add("Mã đoàn viên tối đa 30 ký tự");
            else if (code is not null && codes.TryGetValue(code, out var c)) problems.Add($"Mã đoàn viên trùng dòng {c}");
            var ethnicity = Cell(MemberImportColumns.Ethnicity);
            if (ethnicity is { Length: > 50 }) problems.Add("Dân tộc tối đa 50 ký tự");

            if (problems.Count > 0)
            {
                errors.Add(new MemberImportRowError(row.Row, string.Join("; ", problems), RowText(row)));
                continue;
            }
            phones[phone!] = row.Row;
            if (email is not null) emails[email] = row.Row;
            if (card is not null) cards[card] = row.Row;
            if (code is not null) codes[code] = row.Row;
            valid.Add(new MemberImportRecord(row.Row, name!, phone!, email, gender, dob, unionId, province, ward, code, ethnicity,
                card is null ? null : encryptor.Encrypt(card), card is null ? null : encryptor.BlindIndex(card)));
        }
        return (valid, errors);
    }

    /// <summary>The row back as text for the error file — CCCD masked (Nghị định 13/2023).</summary>
    public static string RowText(SheetRow row) => string.Join(" | ", MemberImportColumns.All.Select(c =>
    {
        var v = row.Cells.GetValueOrDefault(MemberImportColumns.Key(c)) ?? "";
        return c == MemberImportColumns.IdCard && v.Length > 4 ? new string('*', v.Length - 4) + v[^4..] : v;
    }));
}

/// <summary>Runs an import job in the background (Hangfire).</summary>
public interface IImportJobQueue
{
    void Enqueue(Guid jobId);
}

/// <summary>The importer: COPY into a staging table, duplicates against the database found there, then merged (Infrastructure).</summary>
public interface IMemberImporter
{
    Task RunAsync(Guid jobId, CancellationToken ct);
}

// ---------- API ----------

public record ImportJobDto(Guid Id, string FileName, ImportJobStatus Status, int Total, int Processed, int Succeeded, int Failed, int Percent, string? Error,
    bool SendInvites, DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt);

internal static class ImportJobViews
{
    public static ImportJobDto ToDto(ImportJob j) => new(j.Id, j.FileName, j.Status, j.Total, j.Processed, j.Succeeded, j.Failed,
        j.Status == ImportJobStatus.Completed ? 100 : j.Total == 0 ? 0 : (int)(j.Processed * 100L / j.Total), j.Error, j.SendInvites, j.CreatedAt, j.StartedAt,
        j.FinishedAt);
}

public record StartMemberImportCommand(string FileName, byte[] File, bool SendInvites) : IRequest<Guid>;

public sealed class StartMemberImportValidator : AbstractValidator<StartMemberImportCommand>
{
    public StartMemberImportValidator()
    {
        RuleFor(x => x.FileName).Must(n => n.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Chỉ nhận tệp .csv hoặc .xlsx.");
        RuleFor(x => x.File).NotEmpty().WithMessage("Tệp rỗng.").Must(f => f is null || f.Length <= MemberImportColumns.MaxFileBytes)
            .WithMessage("Tệp tối đa 80 MB.");
    }
}

/// <summary>Stores the file with the job and queues it; the page then follows the progress.</summary>
public sealed class StartMemberImportHandler(IApplicationDbContext db, ICurrentUser user, IImportJobQueue queue, IClock clock)
    : IRequestHandler<StartMemberImportCommand, Guid>
{
    public async Task<Guid> Handle(StartMemberImportCommand r, CancellationToken ct)
    {
        // L304: one import at a time — a double click sent two that both passed the check
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.LockAsync("import:members", ct);
        if (await db.ImportJobs.AnyAsync(j => j.Kind == ImportJobKinds.Members && (j.Status == ImportJobStatus.Queued || j.Status == ImportJobStatus.Running), ct))
            throw new ConflictException("Đang có một lượt import chạy, vui lòng chờ xong.", "IMPORT_RUNNING");
        var job = new ImportJob(ImportJobKinds.Members, r.FileName, r.File, r.SendInvites, user.UserId, clock.UtcNow);
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        queue.Enqueue(job.Id);
        return job.Id;
    }
}

public record MemberImportJobsQuery(int Page = 1, int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<ImportJobDto>>, IPagedRequest;

public sealed class MemberImportJobsValidator : AbstractValidator<MemberImportJobsQuery>
{
    public MemberImportJobsValidator() => this.ApplyPagingRules();
}

public sealed class MemberImportJobsHandler(IApplicationDbContext db) : IRequestHandler<MemberImportJobsQuery, PagedResult<ImportJobDto>>
{
    public async Task<PagedResult<ImportJobDto>> Handle(MemberImportJobsQuery r, CancellationToken ct)
    {
        var page = await db.ImportJobs.AsNoTracking().Where(j => j.Kind == ImportJobKinds.Members).OrderByDescending(j => j.CreatedAt).ThenBy(j => j.Id)
            .ToPagedResultAsync(j => new
            {
                j.Id, j.FileName, j.Status, j.Total, j.Processed, j.Succeeded, j.Failed, j.Error, j.SendInvites, j.CreatedAt, j.StartedAt, j.FinishedAt,
            }, r, ct);
        return new PagedResult<ImportJobDto>(page.Items.Select(j => new ImportJobDto(j.Id, j.FileName, j.Status, j.Total, j.Processed, j.Succeeded, j.Failed,
            j.Status == ImportJobStatus.Completed ? 100 : j.Total == 0 ? 0 : (int)(j.Processed * 100L / j.Total), j.Error, j.SendInvites, j.CreatedAt,
            j.StartedAt, j.FinishedAt)).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public record MemberImportJobQuery(Guid Id) : IRequest<ImportJobDto>;

public sealed class MemberImportJobHandler(IApplicationDbContext db) : IRequestHandler<MemberImportJobQuery, ImportJobDto>
{
    public async Task<ImportJobDto> Handle(MemberImportJobQuery r, CancellationToken ct)
    {
        var job = await db.ImportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == r.Id && j.Kind == ImportJobKinds.Members, ct)
                  ?? throw new NotFoundException("Không tìm thấy lượt import.");
        return ImportJobViews.ToDto(job);
    }
}

public record MemberImportErrorsFileQuery(Guid Id) : IRequest<byte[]>;

/// <summary>"Tải file lỗi": the rejected rows as CSV (UTF-8 with BOM, opens in Excel) with the reason in the first column.</summary>
public sealed class MemberImportErrorsFileHandler(IApplicationDbContext db) : IRequestHandler<MemberImportErrorsFileQuery, byte[]>
{
    public async Task<byte[]> Handle(MemberImportErrorsFileQuery r, CancellationToken ct)
    {
        if (!await db.ImportJobs.AnyAsync(j => j.Id == r.Id && j.Kind == ImportJobKinds.Members, ct)) throw new NotFoundException("Không tìm thấy lượt import.");
        var sb = new StringBuilder();
        sb.Append('﻿').Append("Dòng,Lý do,").AppendLine(string.Join(',', MemberImportColumns.All.Select(Quote)));
        await foreach (var e in db.ImportJobErrors.AsNoTracking().Where(x => x.JobId == r.Id).OrderBy(x => x.RowNumber).AsAsyncEnumerable().WithCancellation(ct))
            sb.Append(e.RowNumber).Append(',').Append(Quote(e.Message)).Append(',').AppendLine(string.Join(',', e.RowText.Split(" | ").Select(Quote)));
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    // Leading = + - @ would run as a formula in Excel
    private static string Quote(string v) => "\"" + (v.Length > 0 && "=+-@".Contains(v[0]) ? "'" + v : v).Replace("\"", "\"\"") + "\"";
}

public record MemberImportTemplateQuery : IRequest<byte[]>;

public sealed class MemberImportTemplateHandler(IProductSheets sheets) : IRequestHandler<MemberImportTemplateQuery, byte[]>
{
    public Task<byte[]> Handle(MemberImportTemplateQuery request, CancellationToken ct)
    {
        List<TemplateColumn> columns =
        [
            new(MemberImportColumns.FullName, true, null, null),
            new(MemberImportColumns.Phone, true, "Số di động 10 số (+84 tự đổi về 0)", null),
            new(MemberImportColumns.Email, false, null, null),
            new(MemberImportColumns.IdCard, false, "12 chữ số, được mã hoá khi lưu", null),
            new(MemberImportColumns.DateOfBirth, false, "dd/MM/yyyy", null),
            new(MemberImportColumns.Gender, false, null, ["Nam", "Nữ", "Khác"]),
            new(MemberImportColumns.Union, true, "Mã đơn vị trong cây tổ chức công đoàn", null),
            new(MemberImportColumns.Province, false, "Trống = tỉnh của đơn vị công đoàn", null),
            new(MemberImportColumns.Ward, false, "Mã xã / phường (sau sáp nhập 2025)", null),
            new(MemberImportColumns.MemberCode, false, null, null),
            new(MemberImportColumns.Ethnicity, false, null, null),
        ];
        return Task.FromResult(sheets.ImportTemplate("Tài khoản đoàn viên", columns, new Dictionary<string, string> { ["kind"] = "members" },
        [
            "Tệp lớn (trên 50.000 dòng) nên lưu dạng CSV UTF-8 với cùng dòng tiêu đề; tối đa 400.000 dòng, 80 MB.",
            "Không trùng số điện thoại, email, CCCD, mã đoàn viên trong tệp và với tài khoản đã có.",
            "Tài khoản tạo ra ở trạng thái Chờ kích hoạt, chưa có mật khẩu: đoàn viên kích hoạt bằng mã OTP gửi về số điện thoại.",
        ]));
    }
}
