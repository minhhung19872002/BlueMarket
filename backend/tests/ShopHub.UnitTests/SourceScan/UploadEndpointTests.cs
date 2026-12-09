using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;

namespace ShopHub.UnitTests.SourceScan;

/// <summary>
/// ATTT cấp độ 2 – 4.1 (Phase 15 A3): every endpoint that receives a file checks its magic bytes through the shared
/// <see cref="UploadedFile"/> — a new upload endpoint that reads the file itself fails here.
/// </summary>
public class UploadEndpointTests
{
    private static readonly Type[] FileTypes = [typeof(IFormFile), typeof(IFormFileCollection), typeof(IEnumerable<IFormFile>), typeof(IFormFile[]),
        typeof(List<IFormFile>), typeof(IReadOnlyList<IFormFile>)];

    private static bool TakesFile(ParameterInfo p) =>
        FileTypes.Contains(p.ParameterType)
        || p.ParameterType.GetProperties().Any(prop => FileTypes.Contains(prop.PropertyType)); // a [FromForm] model with a file

    private static IReadOnlyList<MethodInfo> FileEndpoints() =>
        typeof(UploadedFile).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetParameters().Any(TakesFile))
            .ToList();

    /// <summary>Body of the method <paramref name="name"/> whose parameter list mentions IFormFile, in <paramref name="source"/>.</summary>
    private static string? BodyOf(string source, string name)
    {
        foreach (Match m in Regex.Matches(source, $@"\b{Regex.Escape(name)}\s*\("))
        {
            // Parameter list: up to the matching ')'
            int depth = 0, i = m.Index + m.Length - 1;
            for (; i < source.Length; i++)
            {
                if (source[i] == '(') depth++;
                else if (source[i] == ')' && --depth == 0) break;
            }
            if (!source[m.Index..i].Contains("IFormFile", StringComparison.Ordinal)) continue;
            var rest = source[(i + 1)..];
            var arrow = rest.IndexOf("=>", StringComparison.Ordinal);
            var brace = rest.IndexOf('{');
            if (arrow >= 0 && (brace < 0 || arrow < brace)) return rest[..rest.IndexOf(';', arrow)];
            depth = 0;
            for (var j = brace; j < rest.Length; j++)
            {
                if (rest[j] == '{') depth++;
                else if (rest[j] == '}' && --depth == 0) return rest[brace..(j + 1)];
            }
        }
        return null;
    }

    [Fact]
    public void Every_endpoint_taking_a_file_goes_through_the_shared_magic_bytes_check()
    {
        var endpoints = FileEndpoints();
        endpoints.Should().NotBeEmpty("phép quét phải tìm thấy các endpoint nhận tệp");
        var sources = RepoFiles.SourceFiles("ShopHub.Api").Select(f => RepoFiles.WithoutComments(File.ReadAllText(f))).ToList();

        var offenders = new List<string>();
        foreach (var m in endpoints)
        {
            var bodies = sources.Select(s => BodyOf(s, m.Name)).OfType<string>().ToList();
            if (bodies.Count == 0 || bodies.Any(b => !b.Contains("UploadedFile.ReadAsync(", StringComparison.Ordinal)))
                offenders.Add($"{m.DeclaringType!.Name}.{m.Name}");
        }
        offenders.Should().BeEmpty("mọi endpoint nhận IFormFile phải kiểm magic bytes qua UploadedFile.ReadAsync (ATTT 4.1)");
    }

    [Fact]
    public void Only_the_shared_check_reads_an_uploaded_file()
    {
        // Reading the stream anywhere else would skip the check
        var offenders = RepoFiles.SourceFiles("ShopHub.Api")
            .Where(f => !f.EndsWith($"{Path.DirectorySeparatorChar}UploadedFile.cs", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f)), @"\.(OpenReadStream|CopyToAsync|CopyTo)\("))
            .Select(RepoFiles.Relative)
            .ToList();
        offenders.Should().BeEmpty();
        RepoFiles.SourceFiles("ShopHub.Domain", "ShopHub.Application", "ShopHub.Infrastructure")
            .Where(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Contains("IFormFile", StringComparison.Ordinal))
            .Select(RepoFiles.Relative).Should().BeEmpty("tệp tải lên chỉ vào qua tầng API");
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, UploadKinds.Image)]
    [InlineData(new byte[] { (byte)'P', (byte)'K', 3, 4, 20, 0 }, UploadKinds.Xlsx)]
    [InlineData(new byte[] { (byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1' }, UploadKinds.Pdf)]
    [InlineData(new byte[] { (byte)'a', (byte)',', (byte)'b', (byte)'\n' }, UploadKinds.Csv)]
    public void Kinds_are_told_by_the_bytes(byte[] bytes, UploadKinds kind) => UploadedFile.KindOf(bytes).Should().Be(kind);

    [Fact]
    public async Task A_renamed_file_is_refused()
    {
        // An executable renamed .xlsx: no zip signature, and NUL bytes so not text either
        var exe = new byte[] { (byte)'M', (byte)'Z', 0x90, 0, 3, 0, 0, 0 };
        var file = new FormFile(new MemoryStream(exe), 0, exe.Length, "file", "danh-sach.xlsx");
        var read = () => UploadedFile.ReadAsync(file, UploadKinds.Xlsx | UploadKinds.Csv, "Vui lòng chọn tệp.", default);
        (await read.Should().ThrowAsync<UploadRejectedException>()).Which.Message.Should().Be("Nội dung tệp không đúng định dạng.");

        // A text file named .xlsx is refused too: the name and the bytes must agree
        var text = "a,b\n1,2\n"u8.ToArray();
        var renamed = new FormFile(new MemoryStream(text), 0, text.Length, "file", "danh-sach.xlsx");
        await ((Func<Task>)(() => UploadedFile.ReadAsync(renamed, UploadKinds.Xlsx | UploadKinds.Csv, "x", default))).Should().ThrowAsync<UploadRejectedException>();
        var csv = new FormFile(new MemoryStream(text), 0, text.Length, "file", "danh-sach.csv");
        (await UploadedFile.ReadAsync(csv, UploadKinds.Xlsx | UploadKinds.Csv, "x", default)).Should().Equal(text);
    }
}
