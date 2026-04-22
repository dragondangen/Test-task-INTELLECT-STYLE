namespace AuthModule.Options;

public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public bool Enabled { get; set; } = true;
    public string? BotToken { get; set; }
}
