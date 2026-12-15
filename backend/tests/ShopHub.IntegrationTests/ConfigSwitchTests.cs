using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Wave 10 — configuration switches. The ATTT cấp độ 2 parameters (SPEC mục 6) and a few business switches are set on the
/// admin screen; until now the tests only ran on their defaults. Each test changes a switch through the same API the
/// screen uses, checks the very next request obeys it (no stale cache), and puts the value back.
/// </summary>
[Collection(ApiCollection.Name)]
public class ConfigSwitchTests(ApiFactory factory)
{
    private async Task<IAsyncDisposable> SetAsync(params (string Key, string Value)[] changes)
    {
        var admin = await factory.CreateUserAsync(Permissions.SystemParameterView, Permissions.SystemParameterUpdate);
        var previous = new List<(string, string)>();
        foreach (var (key, value) in changes) previous.Add((key, await PutAsync(admin.Client, key, value)));
        return new Restore(async () =>
        {
            foreach (var (key, value) in previous) await PutAsync(admin.Client, key, value);
        });
    }

    /// <summary>Put a value as the admin screen does (with the version just read); returns the old value.</summary>
    private static async Task<string> PutAsync(HttpClient admin, string key, string value)
    {
        var list = (await (await admin.GetAsync("/api/admin/system-parameters")).ReadEnvelopeAsync()).Data;
        var row = list.EnumerateArray().Single(p => p.GetProperty("key").GetString() == key);
        var res = await admin.PutAsJsonAsync($"/api/admin/system-parameters/{key}", new { value, version = row.GetProperty("version").GetUInt32() });
        res.StatusCode.Should().Be(HttpStatusCode.OK, $"{key}={value}: {await res.Content.ReadAsStringAsync()}");
        return row.GetProperty("value").GetString()!;
    }

    private sealed class Restore(Func<Task> undo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await undo();
    }

    [Fact]
    public async Task A_stricter_password_policy_applies_to_the_next_password_change()
    {
        var user = await factory.CreateUserAsync();
        await using (await SetAsync((ParameterKeys.SecurityPasswordMinLength, "12"), (ParameterKeys.SecurityPasswordRequireSpecial, "true")))
        {
            var shortOne = await user.Client.PutAsJsonAsync("/api/account/password", new { currentPassword = ApiFactory.DefaultPassword, newPassword = "Matkhau2027" });
            shortOne.StatusCode.Should().Be(HttpStatusCode.BadRequest, "11 ký tự, không ký tự đặc biệt");
            var noSpecial = await user.Client.PutAsJsonAsync("/api/account/password", new { currentPassword = ApiFactory.DefaultPassword, newPassword = "Matkhau20272027" });
            noSpecial.StatusCode.Should().Be(HttpStatusCode.BadRequest, "đủ dài nhưng thiếu ký tự đặc biệt");
            var ok = await user.Client.PutAsJsonAsync("/api/account/password", new { currentPassword = ApiFactory.DefaultPassword, newPassword = "Matkhau!2027x" });
            ok.StatusCode.Should().Be(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        }

        // Back on the defaults the short password is fine again (the switch really was the reason)
        var relaxed = await factory.CreateUserAsync();
        (await relaxed.Client.PutAsJsonAsync("/api/account/password", new { currentPassword = ApiFactory.DefaultPassword, newPassword = "Matkhau2027" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lowering_the_failed_sign_in_limit_locks_the_account_sooner()
    {
        var user = await factory.CreateUserAsync();
        var anon = factory.CreateClient();
        await using (await SetAsync((ParameterKeys.AuthMaxFailedLogin, "2"), (ParameterKeys.SecurityCaptchaAfterFailures, "10")))
        {
            for (var i = 0; i < 2; i++)
                (await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = "SaiMatKhau9" })).IsSuccessStatusCode.Should().BeFalse();
            var right = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = ApiFactory.DefaultPassword });
            right.IsSuccessStatusCode.Should().BeFalse("sai 2 lần với giới hạn 2 thì tài khoản bị khoá tạm, kể cả mật khẩu đúng");
        }
    }

    [Fact]
    public async Task Lowering_the_address_limit_refuses_the_next_address()
    {
        var user = await factory.CreateUserAsync();
        object Address(string name) => new { receiverName = name, phone = "0912345678", provinceCode = "01", wardCode = "00004", street = "12 Phố Thử", type = "Home", isDefault = false };
        await using (await SetAsync((ParameterKeys.AccountMaxAddresses, "1")))
        {
            (await user.Client.PostAsJsonAsync("/api/account/addresses", Address("A"))).StatusCode.Should().Be(HttpStatusCode.OK);
            var second = await user.Client.PostAsJsonAsync("/api/account/addresses", Address("B"));
            ((int)second.StatusCode).Should().BeOneOf(400, 409);
            (await second.ReadEnvelopeAsync()).Message.Should().NotBeNullOrWhiteSpace();
        }
        (await user.Client.PostAsJsonAsync("/api/account/addresses", Address("B"))).StatusCode.Should().Be(HttpStatusCode.OK, "trả giới hạn về mặc định");
    }

    [Fact]
    public async Task Out_of_range_or_wrongly_typed_switch_values_are_refused()
    {
        var admin = await factory.CreateUserAsync(Permissions.SystemParameterView, Permissions.SystemParameterUpdate);
        var list = (await (await admin.Client.GetAsync("/api/admin/system-parameters")).ReadEnvelopeAsync()).Data;
        JsonElement Row(string key) => list.EnumerateArray().Single(p => p.GetProperty("key").GetString() == key);
        foreach (var (key, value) in new[]
                 {
                     (ParameterKeys.SecurityPasswordMinLength, "abc"), (ParameterKeys.SecurityPasswordMinLength, "-5"),
                     (ParameterKeys.SecurityPasswordMinLength, "99999999999"), (ParameterKeys.AuthMaxFailedLogin, "0"),
                     (ParameterKeys.SecurityPasswordRequireSpecial, "maybe"), (ParameterKeys.AccountMaxAddresses, "-1"),
                 })
        {
            var res = await admin.Client.PutAsJsonAsync($"/api/admin/system-parameters/{key}", new { value, version = Row(key).GetProperty("version").GetUInt32() });
            res.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{key}={value}: {await res.Content.ReadAsStringAsync()}");
        }
    }
}
