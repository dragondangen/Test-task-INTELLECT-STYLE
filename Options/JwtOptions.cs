namespace AuthModule.Options;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "AuthModule";
    public string Audience { get; set; } = "AuthModule.Clients";
    public string SigningKey { get; set; } = "development-only-change-this-jwt-signing-key-32";
    public int AccessTokenMinutes { get; set; } = 60;
}
