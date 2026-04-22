using System.ComponentModel.DataAnnotations;

namespace AuthModule.Contracts;

public sealed class RequestEmailCodeRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
}

public sealed class VerifyEmailCodeRequest
{
    [Required]
    public Guid ChallengeId { get; set; }

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(12, MinimumLength = 4)]
    public string Code { get; set; } = string.Empty;
}

public sealed class RequestTelegramCodeRequest
{
    [Required]
    public long TelegramChatId { get; set; }

    [StringLength(128)]
    public string? TelegramUsername { get; set; }
}

public sealed class VerifyTelegramCodeRequest
{
    [Required]
    public Guid ChallengeId { get; set; }

    [Required]
    public long TelegramChatId { get; set; }

    [Required]
    [StringLength(12, MinimumLength = 4)]
    public string Code { get; set; } = string.Empty;
}

public sealed class RequestTelegramLinkCodeRequest
{
    [Required]
    public long TelegramChatId { get; set; }

    [StringLength(128)]
    public string? TelegramUsername { get; set; }
}

public sealed class VerifyTelegramLinkCodeRequest
{
    [Required]
    public Guid ChallengeId { get; set; }

    [Required]
    public long TelegramChatId { get; set; }

    [Required]
    [StringLength(12, MinimumLength = 4)]
    public string Code { get; set; } = string.Empty;

    [StringLength(128)]
    public string? TelegramUsername { get; set; }

    public bool EnableTwoFactor { get; set; } = true;
}

public sealed class RefreshTokenRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

public sealed class RevokeRefreshTokenRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}
