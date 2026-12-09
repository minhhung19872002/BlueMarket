using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Identity;
using ShopHub.Application.Security;
using ShopHub.Infrastructure.Persistence;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// NĐ 13/2023 (Phase 15 A3, docs/ATTT_CAP_DO_2.md): birth dates are stored encrypted (old plain values are moved at
/// start-up), and back-office lists show a phone number in full only to holders of IAM.PII.VIEW_FULL.
/// </summary>
[Collection(ApiCollection.Name)]
public class PersonalDataTests(ApiFactory factory)
{
    private sealed record Raw(string? Cipher, DateOnly? Plain);

    private Task<Raw> RawBirthDateAsync(Guid userId) => factory.WithDbAsync(db => db.Database
        .SqlQuery<Raw>($"SELECT date_of_birth_cipher AS cipher, date_of_birth AS plain FROM iam.users WHERE id = {userId}").SingleAsync());

    [Fact]
    public async Task A_birth_date_is_stored_encrypted_and_read_back_as_a_date()
    {
        var buyer = await factory.CreateUserAsync();
        (await buyer.Client.PutAsJsonAsync("/api/account/profile", new { fullName = "Đoàn Viên Ngày Sinh", gender = "Female", dateOfBirth = "1990-02-03" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var raw = await RawBirthDateAsync(buyer.Id);
        raw.Plain.Should().BeNull("không còn lưu ngày sinh dạng rõ");
        raw.Cipher.Should().StartWith("v1:").And.NotContain("1990");
        (await factory.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == buyer.Id).Select(u => u.DateOfBirth).SingleAsync()))
            .Should().Be(new DateOnly(1990, 2, 3));
    }

    [Fact]
    public async Task Birth_dates_written_before_the_encryption_are_moved_to_the_encrypted_column_once()
    {
        var member = await factory.CreateUserAsync();
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"UPDATE iam.users SET date_of_birth = DATE '1985-12-31', date_of_birth_cipher = NULL WHERE id = {member.Id}"));

        using (var scope = factory.Services.CreateScope())
        {
            var backfill = scope.ServiceProvider.GetRequiredService<BirthDateBackfill>();
            (await backfill.RunAsync(CancellationToken.None)).Should().BeGreaterThanOrEqualTo(1);
            (await backfill.RunAsync(CancellationToken.None)).Should().Be(0, "chạy lại không còn gì để chuyển");
        }

        var raw = await RawBirthDateAsync(member.Id);
        raw.Plain.Should().BeNull();
        raw.Cipher.Should().StartWith("v1:");
        (await factory.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == member.Id).Select(u => u.DateOfBirth).SingleAsync()))
            .Should().Be(new DateOnly(1985, 12, 31));
    }

    [Fact]
    public async Task Back_office_lists_mask_phone_numbers_unless_the_viewer_may_see_them_in_full()
    {
        var target = await factory.CreateUserAsync(Permissions.UserView);
        var viewer = await factory.CreateUserAsync(Permissions.UserView, Permissions.UserAssignRole);
        var privileged = await factory.CreateUserAsync(Permissions.UserView, Permissions.PiiViewFull);
        var masked = Identifiers.MaskPhone(target.Phone);

        async Task<string?> ListedPhone(HttpClient client)
        {
            var page = await (await client.GetAsync($"/api/admin/users?q={target.Phone}")).ReadEnvelopeAsync();
            return page.Data.GetProperty("items").EnumerateArray().Single().GetProperty("phone").GetString();
        }

        (await ListedPhone(viewer.Client)).Should().Be(masked, "không có quyền IAM.PII.VIEW_FULL: chỉ thấy số đã che");
        (await ListedPhone(privileged.Client)).Should().Be(target.Phone, "có quyền: thấy đầy đủ");
        var detail = await (await viewer.Client.GetAsync($"/api/admin/users/{target.Id}")).ReadEnvelopeAsync();
        detail.Data.GetProperty("phone").GetString().Should().Be(masked);

        // UC03 "Sửa" from the masked form: the untouched masked number keeps the stored one
        (await viewer.Client.PutAsJsonAsync($"/api/admin/users/{target.Id}/staff", new { fullName = "Nhân Viên Đổi Tên", phone = masked }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == target.Id).Select(u => u.Phone).SingleAsync())).Should().Be(target.Phone);
        // Someone else's masked number is not a valid phone
        (await viewer.Client.PutAsJsonAsync($"/api/admin/users/{target.Id}/staff", new { fullName = "Nhân Viên Đổi Tên", phone = "0999***000" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
