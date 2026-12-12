using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.Domain.SystemConfig;

namespace ShopHub.Application.Features.Admin;

// ATTT 4.4 — "khóa API SMS, SMTP... nhập qua giao diện cấu hình hệ thống, lưu mã hóa AES-256"

/// <summary>Source: "database" (typed in the screen), "environment" (variable set on the server) or null (not set).</summary>
public record SecretSettingDto(string Key, string Group, string Label, string Description, string EnvironmentVariable,
    string? Source, string? Hint, DateTimeOffset? UpdatedAt);

public record ListSecretSettingsQuery : IRequest<IReadOnlyList<SecretSettingDto>>;

public sealed class ListSecretSettingsHandler(IApplicationDbContext db, IEnvironmentSecrets environment)
    : IRequestHandler<ListSecretSettingsQuery, IReadOnlyList<SecretSettingDto>>
{
    public async Task<IReadOnlyList<SecretSettingDto>> Handle(ListSecretSettingsQuery request, CancellationToken ct)
    {
        var stored = await db.SecretSettings.AsNoTracking()
            .Select(s => new { s.Key, s.Hint, At = s.UpdatedAt ?? s.CreatedAt }).ToDictionaryAsync(s => s.Key, ct);
        return SecretKeys.All.Select(d => stored.TryGetValue(d.Key, out var s)
                ? new SecretSettingDto(d.Key, d.Group, d.Label, d.Description, d.EnvironmentVariable, "database", s.Hint, s.At)
                : new SecretSettingDto(d.Key, d.Group, d.Label, d.Description, d.EnvironmentVariable,
                    environment.Has(d.EnvironmentVariable) ? "environment" : null, null, null))
            .ToList();
    }
}

public record SetSecretSettingCommand(string Key, string Value) : IRequest<Unit>;

public sealed class SetSecretSettingValidator : AbstractValidator<SetSecretSettingCommand>
{
    public SetSecretSettingValidator()
    {
        RuleFor(x => x.Key).Must(k => SecretKeys.Find(k) is not null).WithMessage("Khoá không được hỗ trợ.");
        RuleFor(x => x.Value).NotEmpty().WithMessage("Vui lòng nhập giá trị.")
            .MaximumLength(1000).WithMessage("Giá trị tối đa 1000 ký tự.")
            .Must(v => v == v?.Trim()).WithMessage("Giá trị không được có khoảng trắng ở đầu hoặc cuối.");
        RuleFor(x => x.Value)
            .Must((x, v) => SecretKeys.Find(x.Key)?.AllowedValues is not { } allowed || allowed.Contains(v, StringComparer.OrdinalIgnoreCase))
            .WithMessage(x => $"Giá trị phải là một trong: {string.Join(", ", SecretKeys.Find(x.Key)?.AllowedValues ?? [])}.");
    }
}

public sealed class SetSecretSettingHandler(IApplicationDbContext db, IDataEncryptor encryptor, ISecretStore store, SecurityAudit audit, ICurrentUser currentUser)
    : IRequestHandler<SetSecretSettingCommand, Unit>
{
    public async Task<Unit> Handle(SetSecretSettingCommand request, CancellationToken ct)
    {
        var cipher = encryptor.Encrypt(request.Value);
        var hint = "••••" + (request.Value.Length >= 8 ? request.Value[^4..] : "");
        var existing = await db.SecretSettings.FirstOrDefaultAsync(s => s.Key == request.Key, ct);
        if (existing is null) db.SecretSettings.Add(new SecretSetting(request.Key, cipher, hint));
        else existing.Replace(cipher, hint);
        await db.SaveChangesAsync(ct);
        store.Invalidate(request.Key);
        // Which key changed, never its value
        await audit.RecordAsync(SecurityAuditActions.SecretChanged, currentUser.UserId, new { key = request.Key, action = "SET" }, ct);
        return Unit.Value;
    }
}

public record ClearSecretSettingCommand(string Key) : IRequest<Unit>;

public sealed class ClearSecretSettingHandler(IApplicationDbContext db, ISecretStore store, SecurityAudit audit, ICurrentUser currentUser)
    : IRequestHandler<ClearSecretSettingCommand, Unit>
{
    public async Task<Unit> Handle(ClearSecretSettingCommand request, CancellationToken ct)
    {
        if (SecretKeys.Find(request.Key) is null) throw new NotFoundException("Khoá không được hỗ trợ.");
        var existing = await db.SecretSettings.FirstOrDefaultAsync(s => s.Key == request.Key, ct);
        if (existing is null) return Unit.Value;
        // Removed outright: a soft-deleted row would keep the ciphertext
        await db.SecretSettings.IgnoreQueryFilters().Where(s => s.Key == request.Key).ExecuteDeleteAsync(ct);
        store.Invalidate(request.Key);
        await audit.RecordAsync(SecurityAuditActions.SecretChanged, currentUser.UserId, new { key = request.Key, action = "CLEAR" }, ct);
        return Unit.Value;
    }
}

/// <summary>Whether an environment variable is set on this server (never its value).</summary>
public interface IEnvironmentSecrets
{
    bool Has(string variable);
    string? Get(string variable);
}
