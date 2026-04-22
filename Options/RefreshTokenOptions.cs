namespace AuthModule.Options;

public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshTokens";

    public int LifetimeDays { get; set; } = 30;
    public string HashPepper { get; set; } = "development-only-change-this-refresh-token-pepper";
}
