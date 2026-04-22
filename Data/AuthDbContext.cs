using AuthModule.Models;
using Microsoft.EntityFrameworkCore;

namespace AuthModule.Data;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    public DbSet<ApplicationUser> Users => Set<ApplicationUser>();
    public DbSet<AuthCode> AuthCodes => Set<AuthCode>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<TelegramChat> TelegramChats => Set<TelegramChat>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(user => user.Id);

            entity.Property(user => user.Email).HasMaxLength(320);
            entity.Property(user => user.NormalizedEmail).HasMaxLength(320);
            entity.Property(user => user.TelegramUsername).HasMaxLength(128);
            entity.Property(user => user.AuthorizationLevel).HasConversion<string>().HasMaxLength(32);

            entity.HasIndex(user => user.NormalizedEmail)
                .IsUnique()
                .HasFilter("\"NormalizedEmail\" IS NOT NULL");

            entity.HasIndex(user => user.TelegramChatId)
                .IsUnique()
                .HasFilter("\"TelegramChatId\" IS NOT NULL");
        });

        modelBuilder.Entity<AuthCode>(entity =>
        {
            entity.ToTable("auth_codes");
            entity.HasKey(code => code.Id);

            entity.Property(code => code.Provider).HasConversion<string>().HasMaxLength(32);
            entity.Property(code => code.Purpose).HasConversion<string>().HasMaxLength(32);
            entity.Property(code => code.Recipient).HasMaxLength(320).IsRequired();
            entity.Property(code => code.CodeHash).HasMaxLength(128).IsRequired();
            entity.Property(code => code.ClientIp).HasMaxLength(64);

            entity.HasIndex(code => new { code.UserId, code.Provider, code.Purpose, code.Recipient });
            entity.HasIndex(code => code.ExpiresAt);

            entity.HasOne(code => code.User)
                .WithMany(user => user.AuthCodes)
                .HasForeignKey(code => code.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(token => token.Id);

            entity.Property(token => token.TokenHash).HasMaxLength(128).IsRequired();
            entity.Property(token => token.AuthProvider).HasConversion<string>().HasMaxLength(32);
            entity.Property(token => token.ReplacedByTokenHash).HasMaxLength(128);
            entity.Property(token => token.ClientIp).HasMaxLength(64);
            entity.Property(token => token.UserAgent).HasMaxLength(512);

            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.ExpiresAt);
            entity.HasIndex(token => new { token.UserId, token.RevokedAt });

            entity.HasOne(token => token.User)
                .WithMany(user => user.RefreshTokens)
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.ToTable("audit_events");
            entity.HasKey(auditEvent => auditEvent.Id);

            entity.Property(auditEvent => auditEvent.Type).HasConversion<string>().HasMaxLength(64);
            entity.Property(auditEvent => auditEvent.Provider).HasConversion<string>().HasMaxLength(32);
            entity.Property(auditEvent => auditEvent.Message).HasMaxLength(1024).IsRequired();
            entity.Property(auditEvent => auditEvent.Recipient).HasMaxLength(320);
            entity.Property(auditEvent => auditEvent.ClientIp).HasMaxLength(64);

            entity.HasIndex(auditEvent => auditEvent.CreatedAt);
            entity.HasIndex(auditEvent => auditEvent.UserId);
            entity.HasIndex(auditEvent => auditEvent.Type);

            entity.HasOne(auditEvent => auditEvent.User)
                .WithMany(user => user.AuditEvents)
                .HasForeignKey(auditEvent => auditEvent.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TelegramChat>(entity =>
        {
            entity.ToTable("telegram_chats");
            entity.HasKey(chat => chat.Id);

            entity.Property(chat => chat.Username).HasMaxLength(128);
            entity.Property(chat => chat.FirstName).HasMaxLength(128);
            entity.Property(chat => chat.LastName).HasMaxLength(128);

            entity.HasIndex(chat => chat.ChatId).IsUnique();
            entity.HasIndex(chat => chat.LastUpdateId);
        });
    }
}
