namespace AuthModule.Contracts;

public sealed record CodeDeliveryResponse(
    Guid ChallengeId,
    DateTimeOffset ExpiresAt,
    string DeliveryChannel);

public sealed record TwoFactorRequiredResponse(
    bool RequiresTwoFactor,
    Guid ChallengeId,
    DateTimeOffset ExpiresAt,
    string DeliveryChannel);

public sealed record TokenResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    Guid UserId,
    string AuthorizationLevel,
    string AuthProvider,
    bool TwoFactorCompleted,
    string? RefreshToken = null,
    DateTimeOffset? RefreshTokenExpiresAt = null);

public sealed record CurrentUserResponse(
    Guid UserId,
    string? Email,
    long? TelegramChatId,
    string? TelegramUsername,
    string AuthorizationLevel,
    bool TelegramTwoFactorEnabled);

public sealed record RevokeRefreshTokenResponse(bool Revoked);
