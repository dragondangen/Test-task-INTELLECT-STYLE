using System.Security.Cryptography;
using System.Text;
using AuthModule.Data;
using AuthModule.Models;
using AuthModule.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AuthModule.Services;

public interface IAuthCodeService
{
    Task<GeneratedAuthCode> IssueAsync(
        ApplicationUser user,
        AuthProvider provider,
        AuthCodePurpose purpose,
        string recipient,
        string? clientIp,
        CancellationToken cancellationToken);

    Task<AuthCodeValidationResult> ValidateAsync(
        Guid challengeId,
        AuthProvider provider,
        AuthCodePurpose purpose,
        string recipient,
        string code,
        CancellationToken cancellationToken);
}

public sealed record GeneratedAuthCode(Guid ChallengeId, string Code, DateTimeOffset ExpiresAt);

public sealed record AuthCodeValidationResult(bool Succeeded, string? Error, ApplicationUser? User);

public sealed class AuthCodeService(
    AuthDbContext dbContext,
    IOptions<AuthCodeOptions> options) : IAuthCodeService
{
    private readonly AuthCodeOptions _options = options.Value;

    public async Task<GeneratedAuthCode> IssueAsync(
        ApplicationUser user,
        AuthProvider provider,
        AuthCodePurpose purpose,
        string recipient,
        string? clientIp,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var normalizedRecipient = NormalizeRecipient(recipient);
        var activeCodes = await dbContext.AuthCodes
            .Where(code =>
                code.UserId == user.Id &&
                code.Provider == provider &&
                code.Purpose == purpose &&
                code.Recipient == normalizedRecipient &&
                code.ConsumedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var activeCode in activeCodes)
        {
            activeCode.ConsumedAt = now;
        }

        var codeValue = GenerateNumericCode(_options.Length);
        var authCode = new AuthCode
        {
            UserId = user.Id,
            Provider = provider,
            Purpose = purpose,
            Recipient = normalizedRecipient,
            CodeHash = Hash(codeValue, provider, purpose, normalizedRecipient),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(_options.LifetimeMinutes),
            ClientIp = clientIp
        };

        dbContext.AuthCodes.Add(authCode);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new GeneratedAuthCode(authCode.Id, codeValue, authCode.ExpiresAt);
    }

    public async Task<AuthCodeValidationResult> ValidateAsync(
        Guid challengeId,
        AuthProvider provider,
        AuthCodePurpose purpose,
        string recipient,
        string code,
        CancellationToken cancellationToken)
    {
        var normalizedRecipient = NormalizeRecipient(recipient);
        var storedCode = await dbContext.AuthCodes
            .Include(authCode => authCode.User)
            .SingleOrDefaultAsync(authCode =>
                authCode.Id == challengeId &&
                authCode.Provider == provider &&
                authCode.Purpose == purpose &&
                authCode.Recipient == normalizedRecipient,
                cancellationToken);

        if (storedCode is null)
        {
            return new AuthCodeValidationResult(false, "Challenge was not found.", null);
        }

        var now = DateTimeOffset.UtcNow;
        if (storedCode.ConsumedAt is not null)
        {
            return new AuthCodeValidationResult(false, "Challenge was already used.", null);
        }

        if (storedCode.ExpiresAt <= now)
        {
            storedCode.ConsumedAt = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            return new AuthCodeValidationResult(false, "Challenge has expired.", null);
        }

        if (storedCode.FailedAttempts >= _options.MaxFailedAttempts)
        {
            storedCode.ConsumedAt = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            return new AuthCodeValidationResult(false, "Too many invalid attempts.", null);
        }

        var actualHash = HashBytes(code, provider, purpose, normalizedRecipient);
        var expectedHash = Convert.FromHexString(storedCode.CodeHash);

        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
        {
            storedCode.FailedAttempts += 1;
            if (storedCode.FailedAttempts >= _options.MaxFailedAttempts)
            {
                storedCode.ConsumedAt = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return new AuthCodeValidationResult(false, "Invalid code.", null);
        }

        storedCode.ConsumedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new AuthCodeValidationResult(true, null, storedCode.User);
    }

    private static string NormalizeRecipient(string recipient) => recipient.Trim();

    private static string GenerateNumericCode(int length)
    {
        var min = (int)Math.Pow(10, length - 1);
        var max = (int)Math.Pow(10, length) - 1;
        return RandomNumberGenerator.GetInt32(min, max + 1).ToString();
    }

    private string Hash(string code, AuthProvider provider, AuthCodePurpose purpose, string recipient) =>
        Convert.ToHexString(HashBytes(code, provider, purpose, recipient));

    private byte[] HashBytes(string code, AuthProvider provider, AuthCodePurpose purpose, string recipient)
    {
        var payload = $"{provider}:{purpose}:{recipient}:{code}:{_options.HashPepper}";
        return SHA256.HashData(Encoding.UTF8.GetBytes(payload));
    }
}
