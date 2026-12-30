using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClientExpiryReminder.API.Services;

/// <summary>Creates the signed tokens (JWT) that prove a sign-in, and the rules to check them.</summary>
public interface ITokenService
{
    (string Token, DateTime ExpiresAt) Create(User user, string roleName);
    TokenValidationParameters ValidationParameters { get; }
}

/// <summary>Singleton: the signing key lives as long as the process.</summary>
public class TokenService : ITokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _time;
    private readonly SymmetricSecurityKey _key;

    public TokenService(IOptions<JwtOptions> options, TimeProvider time, ILogger<TokenService> logger)
    {
        _options = options.Value;
        _time = time;

        byte[] key;
        if (string.IsNullOrWhiteSpace(_options.Key))
        {
            key = RandomNumberGenerator.GetBytes(64);
            logger.LogWarning(
                "Jwt:Key is not set: using a random key, so everyone must sign in again whenever the API restarts. " +
                "Set the environment variable Jwt__Key (or User Secrets in development) to a random value of at least {Bytes} bytes.",
                JwtOptions.MinKeyBytes);
        }
        else
        {
            key = Encoding.UTF8.GetBytes(_options.Key.Trim());
        }

        _key = new SymmetricSecurityKey(key);
        ValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = _options.Issuer,
            ValidAudience = _options.Audience,
            IssuerSigningKey = _key,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = AuthClaims.Name,
            RoleClaimType = AuthClaims.Role
        };
    }

    public TokenValidationParameters ValidationParameters { get; }

    public (string Token, DateTime ExpiresAt) Create(User user, string roleName)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var expiresAt = now.AddMinutes(_options.ExpiryMinutes);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            Subject = new ClaimsIdentity(
            [
                new Claim(AuthClaims.UserId, user.Id.ToString()),
                new Claim(AuthClaims.Name, user.FullName),
                new Claim(AuthClaims.Role, roleName),
                new Claim(AuthClaims.PasswordStamp, PasswordStamp(user.PasswordHash))
            ]),
            SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256)
        });
        return (token, expiresAt);
    }

    /// <summary>Changes whenever the password does; says nothing about the hash itself.</summary>
    public static string PasswordStamp(string passwordHash) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..16];
}
