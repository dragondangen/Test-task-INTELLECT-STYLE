using System.Security.Cryptography;
using System.Text;
using AuthModule.Data;
using AuthModule.Models;
using AuthModule.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AuthModule.Services;

public interface IRefreshTokenService
{
    Task<GeneratedRefreshToken> IssueAsync(
        ApplicationUser user,
        AuthProvider provider,
        bool twoFactorCompleted,
        string? clientIp,
        string? userAgent,
        CancellationToken cancellationToken);

    Task<RefreshTokenRotationResult> RotateAsync(
        string refreshToken,
        string? clientIp,
        string? userAgent,
        CancellationToken cancellationToken);

    Task<bool> RevokeAsync(string refreshToken, CancellationToken cancellationToken);
}

public sealed record GeneratedRefreshToken(string Token, DateTimeOffset ExpiresAt);

public sealed record RefreshTokenRotationResult(
    bool Succeeded,
    string? Error,
    ApplicationUser? User,
    AuthProvider AuthProvider,
    bool TwoFactorCompleted,
    GeneratedRefreshToken? RefreshToken);

public sealed class RefreshTokenService(
    AuthDbContext dbContext,
    IOptions<RefreshTokenOptions> options) : IRefreshTokenService
{
    private readonly RefreshTokenOptions _options = options.Value;

    public async Task<GeneratedRefreshToken> IssueAsync(
        ApplicationUser user,
        AuthProvider provider,
        bool twoFactorCompleted,
        string? clientIp,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var token = GenerateToken();
        var expiresAt = DateTimeOffset.UtcNow.AddDays(_options.LifetimeDays);

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(token),
            AuthProvider = provider,
            TwoFactorCompleted = twoFactorCompleted,
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = expiresAt,
            ClientIp = clientIp,
            UserAgent = userAgent
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return new GeneratedRefreshToken(token, expiresAt);
    }

    public async Task<RefreshTokenRotationResult> RotateAsync(
        string refreshToken,
        string? clientIp,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var tokenHash = Hash(refreshToken);
        var storedToken = await dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        if (storedToken is null)
        {
            return new RefreshTokenRotationResult(false, "Refresh token was not found.", null, AuthProvider.Email, false, null);
        }

        if (storedToken.RevokedAt is not null)
        {
            return new RefreshTokenRotationResult(false, "Refresh token was already revoked.", null, storedToken.AuthProvider, storedToken.TwoFactorCompleted, null);
        }

        if (storedToken.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            storedToken.RevokedAt = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            return new RefreshTokenRotationResult(false, "Refresh token has expired.", null, storedToken.AuthProvider, storedToken.TwoFactorCompleted, null);
        }

        var newRefreshToken = await IssueAsync(
            storedToken.User,
            storedToken.AuthProvider,
            storedToken.TwoFactorCompleted,
            clientIp,
            userAgent,
            cancellationToken);

        storedToken.RevokedAt = DateTimeOffset.UtcNow;
        storedToken.ReplacedByTokenHash = Hash(newRefreshToken.Token);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new RefreshTokenRotationResult(
            true,
            null,
            storedToken.User,
            storedToken.AuthProvider,
            storedToken.TwoFactorCompleted,
            newRefreshToken);
    }

    public async Task<bool> RevokeAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = Hash(refreshToken);
        var storedToken = await dbContext.RefreshTokens
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        if (storedToken is null || storedToken.RevokedAt is not null)
        {
            return false;
        }

        storedToken.RevokedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-", StringComparison.Ordinal)
            .Replace("/", "_", StringComparison.Ordinal)
            .TrimEnd('=');
    }

    private string Hash(string token)
    {
        var payload = $"{token}:{_options.HashPepper}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }
}
