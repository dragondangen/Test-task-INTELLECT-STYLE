using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AuthModule.Contracts;
using AuthModule.Models;
using AuthModule.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AuthModule.Services;

public interface IJwtTokenService
{
    TokenResponse CreateToken(ApplicationUser user, AuthProvider provider, bool twoFactorCompleted);
}

public sealed class JwtTokenService(IOptions<JwtOptions> options) : IJwtTokenService
{
    private readonly JwtOptions _options = options.Value;

    public TokenResponse CreateToken(ApplicationUser user, AuthProvider provider, bool twoFactorCompleted)
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_options.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, user.AuthorizationLevel.ToString()),
            new("auth_level", user.AuthorizationLevel.ToString()),
            new("auth_provider", provider.ToString()),
            new("two_factor", twoFactorCompleted.ToString().ToLowerInvariant()),
            new("amr", provider.ToString().ToLowerInvariant())
        };

        if (twoFactorCompleted)
        {
            claims.Add(new Claim("amr", "mfa"));
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, user.Email));
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
        }

        if (user.TelegramChatId is not null)
        {
            claims.Add(new Claim("telegram_chat_id", user.TelegramChatId.Value.ToString(CultureInfo.InvariantCulture)));
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        return new TokenResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            "Bearer",
            expiresAt,
            user.Id,
            user.AuthorizationLevel.ToString(),
            provider.ToString(),
            twoFactorCompleted);
    }
}
