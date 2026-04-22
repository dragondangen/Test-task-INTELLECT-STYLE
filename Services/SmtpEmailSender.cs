using System.Net;
using System.Net.Mail;
using AuthModule.Options;
using Microsoft.Extensions.Options;

namespace AuthModule.Services;

public interface IEmailSender
{
    Task SendLoginCodeAsync(string email, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}

public sealed class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    IConfiguration configuration,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private readonly SmtpOptions _options = options.Value;

    public async Task SendLoginCodeAsync(string email, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        var userName = configuration["SMTP_USER"] ?? _options.UserName;
        var password = configuration["SMTP_PASS"] ?? _options.Password;
        var fromEmail = _options.FromEmail ?? userName;

        if (!_options.Enabled || string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fromEmail))
        {
            logger.LogWarning("Email delivery is not configured. Login code for {Email}: {Code}", email, code);
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(fromEmail, _options.FromName),
            Subject = "Your access code",
            Body = $"Your access code is {code}. It expires at {expiresAt:O}.",
            IsBodyHtml = false
        };

        message.To.Add(email);

        using var smtp = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            Credentials = new NetworkCredential(userName, password)
        };

        await smtp.SendMailAsync(message, cancellationToken);
    }
}
