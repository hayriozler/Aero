using Aero.Shared.Application.Validators.Logins;
using Aero.Shared.Contracts.Requests;

namespace Aero.Fids.Tests;

public class AuthRequestValidatorTests
{
    private static readonly LoginRequestValidator _login = new();
    private static readonly RefreshRequestValidator _refresh = new();
    private static readonly ChangePasswordRequestValidator _change = new();

    [Fact]
    public void Login_accepts_any_non_empty_credentials()
    {
        Assert.True(_login.Validate(new LoginRequest("admin", "x")).IsValid);
    }

    [Theory]
    [InlineData("", "pw")]
    [InlineData("user", "")]
    public void Login_requires_username_and_password(string user, string password)
    {
        Assert.False(_login.Validate(new LoginRequest(user, password)).IsValid);
    }

    [Fact]
    public void Login_rejects_oversized_values()
    {
        Assert.False(_login.Validate(new LoginRequest(new string('u', 101), "pw")).IsValid);
        Assert.False(_login.Validate(new LoginRequest("user", new string('p', 257))).IsValid);
    }

    [Fact]
    public void Refresh_requires_a_token_within_the_length_limit()
    {
        Assert.True(_refresh.Validate(new RefreshRequest(new string('t', 88))).IsValid);
        Assert.False(_refresh.Validate(new RefreshRequest("")).IsValid);
        Assert.False(_refresh.Validate(new RefreshRequest(new string('t', 513))).IsValid);
    }

    [Fact]
    public void ChangePassword_accepts_a_valid_new_password()
    {
        Assert.True(_change.Validate(new ChangePasswordRequest("old-password", "new-password")).IsValid);
    }

    [Theory]
    [InlineData("", "new-password")]
    [InlineData("old-password", "")]
    [InlineData("old-password", "short")]
    public void ChangePassword_rejects_missing_or_short_values(string current, string next)
    {
        Assert.False(_change.Validate(new ChangePasswordRequest(current, next)).IsValid);
    }

    [Fact]
    public void ChangePassword_rejects_a_new_password_equal_to_the_current_one()
    {
        Assert.False(_change.Validate(new ChangePasswordRequest("same-password", "same-password")).IsValid);
    }

    [Fact]
    public void ChangePassword_rejects_an_oversized_new_password()
    {
        Assert.False(_change.Validate(new ChangePasswordRequest("old-password", new string('p', 257))).IsValid);
    }
}
