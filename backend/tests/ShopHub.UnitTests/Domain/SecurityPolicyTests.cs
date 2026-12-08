using System.Net;
using FluentAssertions;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Identity;

namespace ShopHub.UnitTests.Domain;

// ATTT cấp độ 2 — mục 1.2 (hash), 1.3 (hạn mật khẩu), 2.2 (giới hạn địa chỉ quản trị)
public class SecurityPolicyTests
{
    [Theory]
    [InlineData("10.0.0.0/8", "10.20.30.40", true)]
    [InlineData("10.0.0.0/8", "11.0.0.1", false)]
    [InlineData("203.113.10.5", "203.113.10.5", true)]
    [InlineData("203.113.10.5", "203.113.10.6", false)]
    [InlineData("192.168.1.0/24", "::ffff:192.168.1.77", true)]
    [InlineData("2001:db8::/32", "2001:db8:1::1", true)]
    [InlineData("2001:db8::/32", "10.0.0.1", false)]
    [InlineData("0.0.0.0/0", "8.8.8.8", true)]
    public void Cidr_range_matches_addresses(string cidr, string ip, bool expected) =>
        CidrRange.Parse(cidr).Contains(IPAddress.Parse(ip)).Should().Be(expected);

    [Fact]
    public void Cidr_is_normalised_to_network_and_prefix()
    {
        AdminIpRule.NormaliseCidr(" 10.1.2.3/8 ").Should().Be("10.0.0.0/8");
        AdminIpRule.NormaliseCidr("203.113.10.5").Should().Be("203.113.10.5/32");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("10.0.0.0/33")]
    [InlineData("10.0.0.0/x")]
    [InlineData("")]
    public void Invalid_cidr_is_rejected(string value) =>
        FluentActions.Invoking(() => CidrRange.Parse(value)).Should().Throw<BusinessRuleException>();

    [Fact]
    public void Pbkdf2_hash_verifies_and_is_sha512_based()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash = hasher.Hash("ChoTet2027a");

        hash.Should().StartWith("pbkdf2-sha512$210000$");
        hasher.Verify("ChoTet2027a", hash).Should().BeTrue();
        hasher.Verify("ChoTet2027b", hash).Should().BeFalse();
        hasher.NeedsRehash(hash).Should().BeFalse();
        hasher.Hash("ChoTet2027a").Should().NotBe(hash, "mỗi lần băm có muối ngẫu nhiên riêng");
    }

    [Fact]
    public void Legacy_bcrypt_hash_still_verifies_and_asks_for_rehash()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var legacy = BCrypt.Net.BCrypt.HashPassword("Matkhau123", 4);

        hasher.Verify("Matkhau123", legacy).Should().BeTrue();
        hasher.Verify("Matkhau124", legacy).Should().BeFalse();
        hasher.NeedsRehash(legacy).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("pbkdf2-sha512$abc$xx$yy")]
    [InlineData("pbkdf2-sha512$1000$not-base64$!!")]
    public void Malformed_hash_never_verifies(string hash) =>
        new Pbkdf2PasswordHasher().Verify("anything", hash).Should().BeFalse();

    [Fact]
    public void Password_expires_after_max_age_and_change_resets_the_clock()
    {
        var created = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var user = User.Register("0901234567", null, "hash", "Nguyễn Văn A", created);

        user.IsPasswordExpired(created.AddDays(89), 90).Should().BeFalse();
        user.IsPasswordExpired(created.AddDays(90), 90).Should().BeTrue();
        user.IsPasswordExpired(created.AddDays(900), 0).Should().BeFalse("0 = không hết hạn");

        user.RequirePasswordChange();
        user.ChangePassword("new-hash", created.AddDays(100));

        user.MustChangePassword.Should().BeFalse();
        user.PasswordChangedAt.Should().Be(created.AddDays(100));
        user.IsPasswordExpired(created.AddDays(150), 90).Should().BeFalse();
    }
}
