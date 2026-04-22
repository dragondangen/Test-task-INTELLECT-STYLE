namespace AuthModule.Models;

public sealed class ApplicationUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? Email { get; set; }
    public string? NormalizedEmail { get; set; }
    public long? TelegramChatId { get; set; }
    public string? TelegramUsername { get; set; }
    public AuthorizationLevel AuthorizationLevel { get; set; } = AuthorizationLevel.Guest;
    public bool IsTelegramTwoFactorEnabled { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }
    public ICollection<AuthCode> AuthCodes { get; set; } = new List<AuthCode>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<AuditEvent> AuditEvents { get; set; } = new List<AuditEvent>();
}
