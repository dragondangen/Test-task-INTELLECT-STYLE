using System.Text.Json;
using AuthModule.Contracts;
using AuthModule.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AuthModule.Controllers;

[ApiController]
[Route("api/telegram")]
public sealed class TelegramController(ITelegramUpdateService telegramUpdateService) : ControllerBase
{
    [HttpPost("webhook")]
    [ProducesResponseType(typeof(TelegramWebhookResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<TelegramWebhookResponse>> Webhook(
        [FromBody] JsonElement update,
        CancellationToken cancellationToken)
    {
        var chat = await telegramUpdateService.CaptureUpdateAsync(update, cancellationToken);
        return Ok(new TelegramWebhookResponse(chat is not null, chat));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("poll-updates")]
    [ProducesResponseType(typeof(TelegramPollingResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<TelegramPollingResponse>> PollUpdates(CancellationToken cancellationToken)
    {
        var chats = await telegramUpdateService.PollUpdatesAsync(cancellationToken);
        return Ok(new TelegramPollingResponse(chats));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("chats")]
    [ProducesResponseType(typeof(IReadOnlyList<TelegramChatResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TelegramChatResponse>>> GetKnownChats(CancellationToken cancellationToken)
    {
        var chats = await telegramUpdateService.GetKnownChatsAsync(cancellationToken);
        return Ok(chats);
    }
}
