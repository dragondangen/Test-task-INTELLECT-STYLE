using AuthModule.Data;
using AuthModule.Models;

namespace AuthModule.Services;

public interface IAuditService
{
    Task RecordAsync(
        AuditEventType type,
        bool succeeded,
        string message,
        Guid? userId,
        AuthProvider? provider,
        string? recipient,
        string? clientIp,
        CancellationToken cancellationToken);
}

public sealed class AuditService(AuthDbContext dbContext) : IAuditService
{
    public async Task RecordAsync(
        AuditEventType type,
        bool succeeded,
        string message,
        Guid? userId,
        AuthProvider? provider,
        string? recipient,
        string? clientIp,
        CancellationToken cancellationToken)
    {
        dbContext.AuditEvents.Add(new AuditEvent
        {
            Type = type,
            Succeeded = succeeded,
            Message = message,
            UserId = userId,
            Provider = provider,
            Recipient = recipient,
            ClientIp = clientIp,
            CreatedAt = DateTimeOffset.UtcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
