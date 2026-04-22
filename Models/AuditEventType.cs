namespace AuthModule.Models;

public enum AuditEventType
{
    CodeRequested = 0,
    CodeDeliverySucceeded = 1,
    CodeDeliveryFailed = 2,
    LoginSucceeded = 3,
    LoginFailed = 4,
    TwoFactorSucceeded = 5,
    TelegramLinked = 6,
    RefreshTokenIssued = 7,
    RefreshTokenRotated = 8,
    RefreshTokenRevoked = 9,
    AuthorizationLevelChanged = 10,
    TelegramChatCaptured = 11
}
