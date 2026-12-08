using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Features.Storefront;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC29 tìm kiếm theo ảnh (spec 7.3): the API side; the CLIP / FAISS service is tested in image-search/tests.</summary>
[Collection(ApiCollection.Name)]
public class ImageSearchTests(ApiFactory factory)
{
    // Smallest valid PNG header + IHDR is enough for the magic-byte check
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1];

    private static MultipartFormDataContent Photo(byte[] bytes)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "image", "anh-chup.png");
        return form;
    }

    [Fact]
    public async Task A_photo_returns_visible_products_in_the_services_order()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Đèn ngủ gốm", "Đèn Bàn", 120_000, 10, "Việt Nam"), new("Đèn đọc sách", "Đèn Bàn", 90_000, 10, "Việt Nam")]);
        var first = store.Products.Keys.Single(k => k.StartsWith("Đèn đọc"));
        var second = store.Products.Keys.Single(k => k.StartsWith("Đèn ngủ"));
        factory.ImageSearch.NextHits = [new(store.Products[first], 0.93), new(Guid.NewGuid(), 0.9), new(store.Products[second], 0.71)];

        var response = await factory.CreateClient().PostAsync("/api/search/image", Photo(Png));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var cards = (await response.ReadEnvelopeAsync()).Data;
        // The unknown id (deleted / hidden product) is dropped, the order is the similarity order
        cards.EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).Should().Equal(store.Products[first], store.Products[second]);
        cards[0].GetProperty("minPrice").GetInt64().Should().Be(90_000);

        var junk = await factory.CreateClient().PostAsync("/api/search/image", Photo("not an image at all"u8.ToArray()));
        junk.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await factory.CreateClient().PostAsync("/api/search/image", new MultipartFormDataContent())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Index_sync_sends_cover_images_of_visible_products_and_removes_the_rest()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Ấm siêu tốc", "Đèn Bàn", 150_000, 5, "Việt Nam")]);
        var productId = store.Products.Values.Single();
        var gone = Guid.NewGuid();

        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ImageIndexSync>().SyncAsync([productId, gone], CancellationToken.None);

        factory.ImageSearch.Indexed.Should().Contain(i => i.ProductId == productId && i.ImageUrl == "https://example.invalid/a.webp");
        factory.ImageSearch.Removed.Should().Contain(gone).And.NotContain(productId);
    }

    [Fact]
    public async Task Reindex_needs_the_permission()
    {
        (await factory.CreateClient().PostAsync("/api/admin/search/image-reindex", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var plain = await factory.ClientWithPermissionsAsync();
        (await plain.PostAsync("/api/admin/search/image-reindex", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var before = factory.ImageSearch.ReindexRequests;
        var admin = await factory.ClientWithPermissionsAsync(Permissions.SearchReindex);
        (await admin.PostAsync("/api/admin/search/image-reindex", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        factory.ImageSearch.ReindexRequests.Should().Be(before + 1);
    }
}
