using System.Text.Json;
using AuthModule.Contracts;
using AuthModule.Data;
using AuthModule.Models;
using AuthModule.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AuthModule.Services;

public interface ITelegramUpdateService
{
    Task<TelegramChatResponse?> CaptureUpdateAsync(JsonElement update, CancellationToken cancellationToken);
    Task<IReadOnlyList<TelegramChatResponse>> PollUpdatesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<TelegramChatResponse>> GetKnownChatsAsync(CancellationToken cancellationToken);
}

public sealed class TelegramUpdateService(
    AuthDbContext dbContext,
    HttpClient httpClient,
    IOptions<TelegramOptions> options,
    IConfiguration configuration,
    IAuditService auditService) : ITelegramUpdateService
{
    private readonly TelegramOptions _options = options.Value;

    public async Task<TelegramChatResponse?> CaptureUpdateAsync(JsonElement update, CancellationToken cancellationToken)
    {
        var extractedChat = ExtractChat(update);
        if (extractedChat is null)
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        var chat = await dbContext.TelegramChats
            .SingleOrDefaultAsync(item => item.ChatId == extractedChat.ChatId, cancellationToken);

        if (chat is null)
        {
            chat = new TelegramChat
            {
                ChatId = extractedChat.ChatId,
                FirstSeenAt = now
            };
            dbContext.TelegramChats.Add(chat);
        }

        chat.Username = extractedChat.Username ?? chat.Username;
        chat.FirstName = extractedChat.FirstName ?? chat.FirstName;
        chat.LastName = extractedChat.LastName ?? chat.LastName;
        chat.LastUpdateId = extractedChat.UpdateId ?? chat.LastUpdateId;
        chat.LastSeenAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);
        await auditService.RecordAsync(
            AuditEventType.TelegramChatCaptured,
            true,
            $"Telegram chat captured: {chat.ChatId}",
            null,
            AuthProvider.Telegram,
            chat.ChatId.ToString(),
            null,
            cancellationToken);

        return ToResponse(chat);
    }

    public async Task<IReadOnlyList<TelegramChatResponse>> PollUpdatesAsync(CancellationToken cancellationToken)
    {
        var botToken = configuration["TELEGRAM_BOT_TOKEN"] ?? _options.BotToken;
        if (string.IsNullOrWhiteSpace(botToken))
        {
            throw new InvalidOperationException("Telegram bot token is not configured.");
        }

        var lastUpdateId = await dbContext.TelegramChats
            .Where(chat => chat.LastUpdateId != null)
            .MaxAsync(chat => (long?)chat.LastUpdateId, cancellationToken);

        var offset = lastUpdateId is null ? null : lastUpdateId + 1;
        var url = offset is null
            ? $"https://api.telegram.org/bot{botToken}/getUpdates?timeout=0"
            : $"https://api.telegram.org/bot{botToken}/getUpdates?timeout=0&offset={offset}";

        var response = await httpClient.GetFromJsonAsync<TelegramApiResponse<JsonElement[]>>(url, cancellationToken);
        if (response is null || !response.Ok || response.Result is null)
        {
            throw new InvalidOperationException(response?.Description ?? "Telegram getUpdates failed.");
        }

        var chats = new List<TelegramChatResponse>();
        foreach (var update in response.Result)
        {
            var chat = await CaptureUpdateAsync(update, cancellationToken);
            if (chat is not null)
            {
                chats.Add(chat);
            }
        }

        return chats;
    }

    public async Task<IReadOnlyList<TelegramChatResponse>> GetKnownChatsAsync(CancellationToken cancellationToken) =>
        await dbContext.TelegramChats
            .OrderByDescending(chat => chat.LastSeenAt)
            .Select(chat => ToResponse(chat))
            .ToListAsync(cancellationToken);

    private static ExtractedTelegramChat? ExtractChat(JsonElement update)
    {
        var updateId = TryGetInt64(update, "update_id");
        var message = TryGetProperty(update, "message")
            ?? TryGetProperty(update, "edited_message")
            ?? TryGetProperty(TryGetProperty(update, "callback_query"), "message");

        var chatElement = TryGetProperty(message, "chat");
        var chatId = TryGetInt64(chatElement, "id");
        if (chatId is null)
        {
            return null;
        }

        return new ExtractedTelegramChat(
            chatId.Value,
            TryGetString(chatElement, "username") ?? TryGetString(TryGetProperty(update, "message"), "from", "username"),
            TryGetString(chatElement, "first_name") ?? TryGetString(TryGetProperty(update, "message"), "from", "first_name"),
            TryGetString(chatElement, "last_name") ?? TryGetString(TryGetProperty(update, "message"), "from", "last_name"),
            updateId);
    }

    private static JsonElement? TryGetProperty(JsonElement? element, string name)
    {
        if (element is not { ValueKind: JsonValueKind.Object } objectElement ||
            !objectElement.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value;
    }

    private static long? TryGetInt64(JsonElement? element, string name)
    {
        var property = TryGetProperty(element, name);
        return property is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var value)
            ? value
            : null;
    }

    private static string? TryGetString(JsonElement? element, string name)
    {
        var property = TryGetProperty(element, name);
        return property is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    }

    private static string? TryGetString(JsonElement? element, string parentName, string name) =>
        TryGetString(TryGetProperty(element, parentName), name);

    private static TelegramChatResponse ToResponse(TelegramChat chat) =>
        new(
            chat.ChatId,
            chat.Username,
            chat.FirstName,
            chat.LastName,
            chat.LastUpdateId,
            chat.FirstSeenAt,
            chat.LastSeenAt);

    private sealed record ExtractedTelegramChat(
        long ChatId,
        string? Username,
        string? FirstName,
        string? LastName,
        long? UpdateId);
}
