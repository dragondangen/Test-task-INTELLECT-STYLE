using AuthModule.Contracts;
using AuthModule.Data;
using AuthModule.Models;
using AuthModule.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AuthModule.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin")]
public sealed class AdminController(
    AuthDbContext dbContext,
    IAuditService auditService) : ControllerBase
{
    [HttpGet("users")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminUserResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminUserResponse>>> GetUsers(CancellationToken cancellationToken)
    {
        var users = await dbContext.Users
            .OrderByDescending(user => user.CreatedAt)
            .Select(user => ToResponse(user))
            .ToListAsync(cancellationToken);

        return Ok(users);
    }

    [HttpPut("users/{userId:guid}/authorization-level")]
    [ProducesResponseType(typeof(AdminUserResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAuthorizationLevel(
        Guid userId,
        UpdateAuthorizationLevelRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<AuthorizationLevel>(request.AuthorizationLevel, true, out var authorizationLevel))
        {
            return BadRequest(new { error = "Unknown authorization level." });
        }

        var user = await dbContext.Users.FindAsync([userId], cancellationToken);
        if (user is null)
        {
            return NotFound(new { error = "User was not found." });
        }

        user.AuthorizationLevel = authorizationLevel;
        await dbContext.SaveChangesAsync(cancellationToken);

        await auditService.RecordAsync(
            AuditEventType.AuthorizationLevelChanged,
            true,
            $"Authorization level changed to {authorizationLevel}.",
            user.Id,
            null,
            null,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Ok(ToResponse(user));
    }

    [HttpGet("audit-events")]
    [ProducesResponseType(typeof(IReadOnlyList<AuditEventResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AuditEventResponse>>> GetAuditEvents(
        [FromQuery] Guid? userId,
        [FromQuery] int take = 100,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 500);

        var query = dbContext.AuditEvents.AsNoTracking();
        if (userId is not null)
        {
            query = query.Where(auditEvent => auditEvent.UserId == userId);
        }

        var events = await query
            .OrderByDescending(auditEvent => auditEvent.CreatedAt)
            .Take(take)
            .Select(auditEvent => new AuditEventResponse(
                auditEvent.Id,
                auditEvent.UserId,
                auditEvent.Type.ToString(),
                auditEvent.Provider == null ? null : auditEvent.Provider.ToString(),
                auditEvent.Succeeded,
                auditEvent.Message,
                auditEvent.Recipient,
                auditEvent.ClientIp,
                auditEvent.CreatedAt))
            .ToListAsync(cancellationToken);

        return Ok(events);
    }

    private static AdminUserResponse ToResponse(ApplicationUser user) =>
        new(
            user.Id,
            user.Email,
            user.TelegramChatId,
            user.TelegramUsername,
            user.AuthorizationLevel.ToString(),
            user.IsTelegramTwoFactorEnabled,
            user.CreatedAt,
            user.LastLoginAt);
}
