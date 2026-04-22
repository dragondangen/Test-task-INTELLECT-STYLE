using System.ComponentModel.DataAnnotations;

namespace AuthModule.Contracts;

public sealed class UpdateAuthorizationLevelRequest
{
    [Required]
    public string AuthorizationLevel { get; set; } = string.Empty;
}

public sealed record AdminUserResponse(
    Guid UserId,
    string? Email,
    long? TelegramChatId,
    string? TelegramUsername,
    string AuthorizationLevel,
    bool TelegramTwoFactorEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

public sealed record AuditEventResponse(
    Guid Id,
    Guid? UserId,
    string Type,
    string? Provider,
    bool Succeeded,
    string Message,
    string? Recipient,
    string? ClientIp,
    DateTimeOffset CreatedAt);
