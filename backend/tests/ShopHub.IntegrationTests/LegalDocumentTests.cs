using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;
using SkiaSharp;

namespace ShopHub.IntegrationTests;

/// <summary>UC07 / UC08: one tax code per shop; legal papers as a list that the operator reviews, replaced papers wait again.</summary>
[Collection(ApiCollection.Name)]
public class LegalDocumentTests(ApiFactory factory)
{
    private static byte[] Image()
    {
        using var bmp = new SKBitmap(300, 300);
        using (var canvas = new SKCanvas(bmp)) canvas.Clear(new SKColor((byte)Random.Shared.Next(256), 90, 160));
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 90).ToArray();
    }

    private static async Task<string> UploadKycAsync(HttpClient client)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Image());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "giay.png");
        var res = await client.PostAsync("/api/media/kyc", form);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync()).Data.Str("id");
    }

    private async Task<HttpResponseMessage> RegisterBusinessAsync(TestUser owner, string taxCode) =>
        await owner.Client.PostAsJsonAsync("/api/seller/shops", new
        {
            name = $"Công ty {Guid.NewGuid():N}"[..20],
            type = "Business",
            warehouse = new { contactName = "Kho", phone = "0912345678", provinceCode = "01", wardCode = "00004", street = "1 Phố Thử" },
            business = new { legalName = "Công ty TNHH Thử", taxCode, licenseAssetId = await UploadKycAsync(owner.Client) },
            bank = new { bankCode = "VCB", accountNo = "0011002233445", accountName = "Cong ty Thu" },
        });

    // Deep test round D (concurrency): "one tax code, one shop" and "one shop name" were checked before the insert with nothing
    // holding the check: registrations sent at the same moment all passed it.
    [Fact]
    public async Task Registrations_sent_at_the_same_moment_with_one_tax_code_or_one_name_make_one_shop()
    {
        async Task<HttpStatusCode[]> RaceAsync(Func<int, (string Name, string TaxCode)> pick)
        {
            var owners = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => factory.CreateUserAsync()));
            var licences = await Task.WhenAll(owners.Select(o => UploadKycAsync(o.Client)));
            var sends = owners.Select((o, i) =>
            {
                var (name, taxCode) = pick(i);
                return o.Client.PostAsJsonAsync("/api/seller/shops", new
                {
                    name, type = "Business",
                    warehouse = new { contactName = "Kho", phone = "0912345678", provinceCode = "01", wardCode = "00004", street = "1 Phố Thử" },
                    business = new { legalName = "Công ty TNHH Thử", taxCode, licenseAssetId = licences[i] },
                    bank = new { bankCode = "VCB", accountNo = "0011002233445", accountName = "Cong ty Thu" },
                });
            });
            return (await Task.WhenAll(sends)).Select(r => r.StatusCode).ToArray();
        }

        var taxCode = $"04{Random.Shared.Next(10_000_000, 99_999_999)}";
        var sameTax = await RaceAsync(_ => ($"Công ty {Guid.NewGuid():N}"[..20], taxCode));
        sameTax.Count(s => s == HttpStatusCode.OK).Should().Be(1, string.Join(",", sameTax));
        sameTax.Where(s => s != HttpStatusCode.OK).Should().AllBeEquivalentTo(HttpStatusCode.Conflict);
        (await factory.WithDbAsync(db => db.ShopKycs.CountAsync(k => k.TaxCode == taxCode))).Should().Be(1);

        var name = $"Cửa hàng {Guid.NewGuid():N}"[..22];
        var sameName = await RaceAsync(_ => (name, $"05{Random.Shared.Next(10_000_000, 99_999_999)}"));
        sameName.Count(s => s == HttpStatusCode.OK).Should().Be(1, string.Join(",", sameName));
        sameName.Where(s => s != HttpStatusCode.OK).Should().AllBeEquivalentTo(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_tax_code_registers_one_shop_and_legal_papers_are_reviewed_one_by_one()
    {
        var taxCode = $"03{Random.Shared.Next(10_000_000, 99_999_999)}";
        var owner = await factory.CreateUserAsync();
        var first = await RegisterBusinessAsync(owner, taxCode);
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var shopId = Guid.Parse((await first.ReadEnvelopeAsync()).Data.GetString()!);
        var other = await factory.CreateUserAsync();
        var dup = await RegisterBusinessAsync(other, taxCode);
        dup.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await dup.Content.ReadAsStringAsync()).Should().Contain("Mã số thuế đã được đăng ký");

        // Papers: add two, the operator approves one and rejects the other with a reason
        var basePath = $"/api/seller/shops/{shopId}/legal-documents";
        var licenceId = (await (await owner.Client.PostAsJsonAsync(basePath, new
        {
            type = "BusinessLicense", title = "Giấy chứng nhận ĐKKD", number = "0123/ĐKKD", assetId = await UploadKycAsync(owner.Client),
        })).ReadEnvelopeAsync<Guid>()).Data;
        var foodId = (await (await owner.Client.PostAsJsonAsync(basePath, new
        {
            type = "FoodSafety", title = "Giấy chứng nhận ATTP", expiresOn = "2027-12-31", assetId = await UploadKycAsync(owner.Client),
        })).ReadEnvelopeAsync<Guid>()).Data;
        var mine = (await (await owner.Client.GetAsync(basePath)).ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        mine.Should().HaveCount(2).And.OnlyContain(d => d.Str("status") == "Pending" && d.Str("fileUrl").Length > 0);

        var admin = await factory.CreateUserAsync(Permissions.ShopReview, Permissions.ShopView);
        var review = $"/api/admin/shops/{shopId}/legal-documents";
        (await admin.Client.PostAsJsonAsync($"{review}/{licenceId}/review", new { approve = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.Client.PostAsJsonAsync($"{review}/{foodId}/review", new { approve = false })).StatusCode.Should().Be(HttpStatusCode.Conflict,
            "từ chối cần lý do");
        (await admin.Client.PostAsJsonAsync($"{review}/{foodId}/review", new { approve = false, reason = "Ảnh mờ" })).StatusCode.Should().Be(HttpStatusCode.OK);

        // An approved paper cannot be deleted, only replaced — and the replacement waits for review again
        (await owner.Client.DeleteAsync($"{basePath}/{licenceId}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await owner.Client.PutAsJsonAsync($"{basePath}/{licenceId}", new
        {
            type = "BusinessLicense", title = "Giấy chứng nhận ĐKKD (thay đổi lần 2)", assetId = await UploadKycAsync(owner.Client),
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var listed = (await (await admin.Client.GetAsync(review)).ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        listed.Single(d => d.Str("id") == licenceId.ToString()).Str("status").Should().Be("Pending");
        listed.Single(d => d.Str("id") == foodId.ToString()).Str("rejectReason").Should().Be("Ảnh mờ");
        (await owner.Client.DeleteAsync($"{basePath}/{foodId}")).StatusCode.Should().Be(HttpStatusCode.OK, "giấy bị từ chối thì xoá được");

        // Another shop's staff never sees these papers
        (await other.Client.GetAsync(basePath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
