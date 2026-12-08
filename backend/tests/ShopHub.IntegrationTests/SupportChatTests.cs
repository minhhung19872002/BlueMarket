using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC55: a buyer chats with customer service; operators answer from the admin inbox.</summary>
[Collection(ApiCollection.Name)]
public class SupportChatTests(ApiFactory factory)
{
    [Fact]
    public async Task Buyer_and_operator_exchange_messages()
    {
        var buyer = await factory.CreateUserAsync();
        var operatorClient = await factory.ClientWithPermissionsAsync(Permissions.SupportChat);
        (await factory.CreateClient().GetAsync("/api/support/chat")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await buyer.Client.GetAsync("/api/admin/support/conversations")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var empty = (await (await buyer.Client.GetAsync("/api/support/chat")).ReadEnvelopeAsync()).Data;
        empty.GetProperty("messages").GetArrayLength().Should().Be(0);

        (await buyer.Client.PostAsJsonAsync("/api/support/chat/messages", new { body = "Tôi chưa nhận được phiếu quà tặng" })).EnsureSuccessStatusCode();
        (await buyer.Client.PostAsJsonAsync("/api/support/chat/messages", new { body = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var inbox = (await (await operatorClient.GetAsync("/api/admin/support/conversations?filter=Unread&pageSize=100")).ReadEnvelopeAsync()).Data
            .GetProperty("items").EnumerateArray().ToList();
        var row = inbox.Single(r => r.GetProperty("userId").GetGuid() == buyer.Id);
        row.GetProperty("unread").GetInt32().Should().Be(1);
        row.GetProperty("userPhoneMasked").GetString().Should().Contain("****");
        var id = row.GetProperty("id").GetGuid();

        (await (await operatorClient.GetAsync($"/api/admin/support/conversations/{id}/messages")).ReadEnvelopeAsync()).Data.GetArrayLength().Should().Be(1);
        (await operatorClient.PostAsJsonAsync($"/api/admin/support/conversations/{id}/messages", new { body = "Chúng tôi đang kiểm tra giúp anh/chị." }))
            .EnsureSuccessStatusCode();

        var mine = (await (await buyer.Client.GetAsync("/api/support/chat")).ReadEnvelopeAsync()).Data;
        mine.GetProperty("unread").GetInt32().Should().Be(1);
        var messages = mine.GetProperty("messages").EnumerateArray().ToList();
        messages.Should().HaveCount(2);
        messages[1].GetProperty("fromStaff").GetBoolean().Should().BeTrue();
        (await buyer.Client.PostAsync("/api/support/chat/read", null)).EnsureSuccessStatusCode();
        (await (await buyer.Client.GetAsync("/api/support/chat")).ReadEnvelopeAsync()).Data.GetProperty("unread").GetInt32().Should().Be(0);

        // Closing, then the buyer writing again, reopens it
        (await operatorClient.PostAsJsonAsync($"/api/admin/support/conversations/{id}", new { close = true })).EnsureSuccessStatusCode();
        (await buyer.Client.PostAsJsonAsync("/api/support/chat/messages", new { body = "Cảm ơn" })).EnsureSuccessStatusCode();
        (await (await buyer.Client.GetAsync("/api/support/chat")).ReadEnvelopeAsync()).Data.GetProperty("status").GetString().Should().Be("Open");
    }
}
