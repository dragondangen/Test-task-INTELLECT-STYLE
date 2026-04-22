namespace AuthModule.Options;

public sealed class AuthCodeOptions
{
    public const string SectionName = "AuthCodes";

    public int Length { get; set; } = 6;
    public int LifetimeMinutes { get; set; } = 10;
    public int MaxFailedAttempts { get; set; } = 5;
    public string HashPepper { get; set; } = "development-only-change-this-auth-code-pepper";
}
