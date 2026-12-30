using System.Security.Claims;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>Authorisation policies. Without one, an endpoint needs any signed-in user.</summary>
public static class AuthPolicies
{
    /// <summary>Only super admins: managing users, system diagnostics.</summary>
    public const string SuperAdminOnly = nameof(SuperAdminOnly);
}

/// <summary>Claim names used in the sign-in token.</summary>
public static class AuthClaims
{
    public const string UserId = "sub";
    public const string Name = "name";
    public const string Role = "role";

    /// <summary>Fingerprint of the password hash: a changed or reset password ends older sign-ins.</summary>
    public const string PasswordStamp = "pwd";

    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(UserId), out var id)
            ? id
            : throw new UnauthorizedException("Please sign in.");
}
