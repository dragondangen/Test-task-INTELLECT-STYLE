using System.Text.Json.Serialization;

namespace AuthModule.Contracts;

public sealed record TelegramChatResponse(
    long ChatId,
    string? Username,
    string? FirstName,
    string? LastName,
    long? LastUpdateId,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt);

public sealed record TelegramPollingResponse(IReadOnlyList<TelegramChatResponse> Chats);

public sealed record TelegramWebhookResponse(bool Captured, TelegramChatResponse? Chat);

public sealed class TelegramApiResponse<T>
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("result")]
    public T? Result { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}
