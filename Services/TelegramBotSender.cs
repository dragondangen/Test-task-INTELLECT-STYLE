using System.Net.Http.Json;
using AuthModule.Options;
using Microsoft.Extensions.Options;

namespace AuthModule.Services;

public interface ITelegramSender
{
    Task SendLoginCodeAsync(long chatId, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}

public sealed class TelegramBotSender(
    HttpClient httpClient,
    IOptions<TelegramOptions> options,
    IConfiguration configuration,
    ILogger<TelegramBotSender> logger) : ITelegramSender
{
    private readonly TelegramOptions _options = options.Value;

    public async Task SendLoginCodeAsync(long chatId, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        var botToken = configuration["TELEGRAM_BOT_TOKEN"] ?? _options.BotToken;
        if (!_options.Enabled || string.IsNullOrWhiteSpace(botToken))
        {
            logger.LogWarning("Telegram delivery is not configured. Login code for chat {ChatId}: {Code}", chatId, code);
            return;
        }

        var request = new
        {
            chat_id = chatId,
            text = $"Your access code is {code}. It expires at {expiresAt:O}.",
            disable_notification = false
        };

        var response = await httpClient.PostAsJsonAsync(
            $"https://api.telegram.org/bot{botToken}/sendMessage",
            request,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogWarning("Telegram API returned {StatusCode}: {Body}", response.StatusCode, body);
            response.EnsureSuccessStatusCode();
        }
    }
}
