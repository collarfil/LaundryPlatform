using System.Text;
using Laundry.Domain.Common;
using Laundry.Domain.Security;

namespace Laundry.Domain.UnitTests;

public class SecurityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    // RFC 6238 Appendix B test vectors (SHA-1 key "12345678901234567890"), last 6 digits.
    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    public void Totp_matches_rfc6238_test_vectors(long unixTime, string expected)
    {
        var key = Encoding.ASCII.GetBytes("12345678901234567890");
        Assert.Equal(expected, Totp.Compute(key, unixTime / 30));
    }

    [Fact]
    public void Totp_accepts_current_code_once_and_rejects_replay()
    {
        var secret = Totp.NewSecret();
        var code = Totp.Compute(Totp.Base32Decode(secret), Totp.CurrentStep(Now));

        var step = Totp.Verify(secret, code, Now, lastUsedStep: 0);
        Assert.NotNull(step);
        Assert.Null(Totp.Verify(secret, code, Now, lastUsedStep: step!.Value)); // same code again
        var wrong = ((int.Parse(code) + 1) % 1_000_000).ToString("D6");
        Assert.Null(Totp.Verify(secret, wrong, Now, lastUsedStep: 0));        // wrong code
    }

    [Fact]
    public void Base32_round_trips()
    {
        var bytes = new byte[] { 1, 2, 3, 250, 255, 0, 17 };
        Assert.Equal(bytes, Totp.Base32Decode(Totp.Base32Encode(bytes)));
    }

    [Theory]
    [InlineData("short1", false)]
    [InlineData("allletters", false)]
    [InlineData("12345678", false)]
    [InlineData("Password123", false)]
    [InlineData("Laundry2026x", true)]
    public void Password_policy(string password, bool ok) =>
        Assert.Equal(ok, PasswordPolicy.Validate(password, "owner@shop.ng") is null);

    [Fact]
    public void Password_must_not_contain_email_name() =>
        Assert.NotNull(PasswordPolicy.Validate("adebayo2026", "adebayo@shop.ng"));

    [Fact]
    public void Five_wrong_passwords_lock_the_account()
    {
        var user = new AppUser(Guid.NewGuid(), Guid.NewGuid(), "A", "a@b.ng", "hash", UserRole.Attendant, Now);
        for (var i = 0; i < 4; i++) user.RecordFailedLogin(Now, 5, TimeSpan.FromMinutes(15));
        Assert.False(user.IsLockedOut(Now));
        user.RecordFailedLogin(Now, 5, TimeSpan.FromMinutes(15));
        Assert.True(user.IsLockedOut(Now.AddMinutes(14)));
        Assert.False(user.IsLockedOut(Now.AddMinutes(16)));
    }

    [Fact]
    public void Password_role_and_status_changes_invalidate_existing_sessions()
    {
        var user = new AppUser(Guid.NewGuid(), Guid.NewGuid(), "A", "a@b.ng", "hash", UserRole.BusinessAdmin, Now);
        var s0 = user.SecurityStamp;
        user.ChangeRole(UserRole.Attendant);
        var s1 = user.SecurityStamp;
        user.ChangePasswordHash("new");
        var s2 = user.SecurityStamp;
        user.SetActive(false);
        Assert.Equal(4, new[] { s0, s1, s2, user.SecurityStamp }.Distinct().Count());

        var unchanged = user.SecurityStamp;
        user.SetActive(false); // no change -> stamp kept
        Assert.Equal(unchanged, user.SecurityStamp);
    }
}
