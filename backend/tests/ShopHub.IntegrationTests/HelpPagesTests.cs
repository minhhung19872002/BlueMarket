using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Seed;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 15 A2 (UC54 / UC55): the payment, warranty and seller guide pages are seeded next to the other policy pages, the
/// seed never overwrites a page edited by hand (it also runs against the live demo database), and the internal "sample
/// content" note shows only in demo mode.
/// </summary>
[Collection(ApiCollection.Name)]
public class HelpPagesTests(ApiFactory factory)
{
    // The UC55 items besides the help center itself (HSMT: mua hàng, bán hàng, đổi trả, thanh toán, bảo hành,
    // quyền riêng tư, điều khoản) and the security policy (UC54) the privacy page points to
    private static readonly string[] Uc55Slugs =
        ["huong-dan-mua-hang", "huong-dan-ban-hang", "chinh-sach-tra-hang", "chinh-sach-thanh-toan", "chinh-sach-bao-hanh", "chinh-sach-bao-mat",
         "chinh-sach-quyen-rieng-tu", "dieu-khoan-su-dung"];

    private async Task SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ContentSeeder>().SeedAsync(CancellationToken.None);
    }

    private async Task SetSiteModeAsync(string value)
    {
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.SiteMode).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, value)));
        factory.Services.GetRequiredService<ISystemParameters>().Invalidate(ParameterKeys.SiteMode);
    }

    [Fact]
    public async Task Running_the_content_seed_twice_adds_missing_pages_and_never_overwrites_an_edited_one()
    {
        const string edited = "<p>Nội dung Ban tổ chức đã sửa tay.</p>";
        await factory.WithDbAsync(async db =>
        {
            await db.CmsPages.Where(p => p.Slug == "chinh-sach-thanh-toan").ExecuteUpdateAsync(u => u.SetProperty(p => p.Content, edited));
            return await db.CmsPages.Where(p => p.Slug == "huong-dan-ban-hang").ExecuteDeleteAsync();
        });

        await SeedAsync();
        await SeedAsync();

        var pages = await factory.WithDbAsync(db => db.CmsPages.AsNoTracking().Where(p => Uc55Slugs.Contains(p.Slug)).Select(p => new { p.Slug, p.Content, p.IsPublished }).ToListAsync());
        pages.Select(p => p.Slug).Should().BeEquivalentTo(Uc55Slugs, "mỗi trang đúng một bản, không nhân đôi khi gieo lại");
        pages.Should().OnlyContain(p => p.IsPublished);
        pages.Single(p => p.Slug == "chinh-sach-thanh-toan").Content.Should().Be(edited, "gieo lại không ghi đè trang đã sửa");
        pages.Single(p => p.Slug == "huong-dan-ban-hang").Content.Should().Contain("Đăng ký cửa hàng", "trang thiếu được gieo lại");
    }

    [Fact]
    public async Task Help_center_lists_every_UC55_page_and_the_sample_note_shows_only_in_demo_mode()
    {
        var help = await (await factory.CreateClient().GetAsync("/api/help")).ReadEnvelopeAsync();
        help.Data.EnumerateArray().Select(i => i.GetProperty("slug").GetString()).Should().Contain(Uc55Slugs);

        try
        {
            await SetSiteModeAsync(SiteMode.Demo);
            // (chinh-sach-thanh-toan is left out: the seed test above may have replaced its text by an edit)
            foreach (var slug in new[] { "chinh-sach-bao-hanh", "huong-dan-ban-hang" })
            {
                var page = await (await factory.CreateClient().GetAsync($"/api/cms/{slug}")).ReadEnvelopeAsync();
                page.Data.GetProperty("content").GetString().Should().Contain(CmsDemoNote.Text, $"{slug}: chế độ demo hiện ghi chú nội bộ");
            }

            await SetSiteModeAsync(SiteMode.Live);
            foreach (var slug in new[] { "chinh-sach-bao-hanh", "huong-dan-ban-hang" })
            {
                var page = await (await factory.CreateClient().GetAsync($"/api/cms/{slug}")).ReadEnvelopeAsync();
                var content = page.Data.GetProperty("content").GetString();
                content.Should().NotContain(CmsDemoNote.Text, $"{slug}: chạy thật không hiện ghi chú nội bộ");
                content.Should().Contain("<h2>", "phần nội dung còn nguyên");
            }
            var found = await (await factory.CreateClient().GetAsync("/api/help?q=noi%20dung%20mau%20phap%20che")).ReadEnvelopeAsync();
            found.Data.GetArrayLength().Should().Be(0, "chạy thật: không tìm ra trang theo ghi chú đã ẩn");
        }
        finally
        {
            await SetSiteModeAsync(SiteMode.Demo);
        }
    }

    [Fact]
    public async Task Privacy_policy_is_its_own_page_about_the_consent_and_rights_the_site_implements()
    {
        // UC55 "Xem chính sách quyền riêng tư" (Phase 15): seeded if missing, separate from chinh-sach-bao-mat
        await factory.WithDbAsync(db => db.CmsPages.Where(p => p.Slug == "chinh-sach-quyen-rieng-tu").ExecuteDeleteAsync());
        await SeedAsync();
        var page = (await (await factory.CreateClient().GetAsync("/api/cms/chinh-sach-quyen-rieng-tu")).ReadEnvelopeAsync()).Data;
        page.GetProperty("title").GetString().Should().Be("Chính sách quyền riêng tư");
        var content = page.GetProperty("content").GetString();
        content.Should().Contain("13/2023/NĐ-CP").And.Contain("/trang/chinh-sach-bao-mat").And.Contain("bản ghi đồng ý")
            .And.Contain("Tải dữ liệu").And.Contain("xoá tài khoản");
        var security = (await (await factory.CreateClient().GetAsync("/api/cms/chinh-sach-bao-mat")).ReadEnvelopeAsync()).Data;
        security.GetProperty("title").GetString().Should().NotBe("Chính sách quyền riêng tư");
    }
}
