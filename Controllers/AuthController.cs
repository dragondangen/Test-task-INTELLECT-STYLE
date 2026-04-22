using System.Globalization;
using System.Security.Claims;
using AuthModule.Contracts;
using AuthModule.Data;
using AuthModule.Models;
using AuthModule.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AuthModule.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    AuthDbContext dbContext,
    IAuthCodeService authCodeService,
    IEmailSender emailSender,
    ITelegramSender telegramSender,
    IJwtTokenService jwtTokenService,
    IRefreshTokenService refreshTokenService,
    IAuditService auditService) : ControllerBase
{
    [HttpPost("email/request-code")]
    [EnableRateLimiting("AuthCodeRequests")]
    [ProducesResponseType(typeof(CodeDeliveryResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CodeDeliveryResponse>> RequestEmailCode(
        RequestEmailCodeRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var normalizedEmail = NormalizeEmail(email);
        var user = await dbContext.Users.SingleOrDefaultAsync(
            item => item.NormalizedEmail == normalizedEmail,
            cancellationToken);

        if (user is null)
        {
            user = new ApplicationUser
            {
                Email = email,
                NormalizedEmail = normalizedEmail,
                AuthorizationLevel = AuthorizationLevel.Guest
            };
            dbContext.Users.Add(user);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (!string.Equals(user.Email, email, StringComparison.Ordinal))
        {
            user.Email = email;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var issuedCode = await authCodeService.IssueAsync(
            user,
            AuthProvider.Email,
            AuthCodePurpose.Login,
            normalizedEmail,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await auditService.RecordAsync(
            AuditEventType.CodeRequested,
            true,
            "Email login code requested.",
            user.Id,
            AuthProvider.Email,
            normalizedEmail,
            ClientIp,
            cancellationToken);

        var deliveryError = await TrySendEmailCodeAsync(user, email, issuedCode.Code, issuedCode.ExpiresAt, cancellationToken);
        if (deliveryError is not null)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = deliveryError });
        }

        return Ok(new CodeDeliveryResponse(issuedCode.ChallengeId, issuedCode.ExpiresAt, "email"));
    }

    [HttpPost("email/verify")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TwoFactorRequiredResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyEmailCode(
        VerifyEmailCodeRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var validation = await authCodeService.ValidateAsync(
            request.ChallengeId,
            AuthProvider.Email,
            AuthCodePurpose.Login,
            normalizedEmail,
            request.Code,
            cancellationToken);

        if (!validation.Succeeded || validation.User is null)
        {
            await auditService.RecordAsync(
                AuditEventType.LoginFailed,
                false,
                validation.Error ?? "Email login failed.",
                validation.User?.Id,
                AuthProvider.Email,
                normalizedEmail,
                ClientIp,
                cancellationToken);

            return BadRequest(new { error = validation.Error });
        }

        var user = validation.User;
        if (user.IsTelegramTwoFactorEnabled && user.TelegramChatId is long chatId)
        {
            var recipient = chatId.ToString(CultureInfo.InvariantCulture);
            var twoFactorCode = await authCodeService.IssueAsync(
                user,
                AuthProvider.Telegram,
                AuthCodePurpose.TwoFactor,
                recipient,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);

            await auditService.RecordAsync(
                AuditEventType.CodeRequested,
                true,
                "Telegram 2FA code requested.",
                user.Id,
                AuthProvider.Telegram,
                recipient,
                ClientIp,
                cancellationToken);

            var deliveryError = await TrySendTelegramCodeAsync(user, chatId, twoFactorCode.Code, twoFactorCode.ExpiresAt, cancellationToken);
            if (deliveryError is not null)
            {
                return StatusCode(StatusCodes.Status502BadGateway, new { error = deliveryError });
            }

            return Ok(new TwoFactorRequiredResponse(true, twoFactorCode.ChallengeId, twoFactorCode.ExpiresAt, "telegram"));
        }

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await auditService.RecordAsync(
            AuditEventType.LoginSucceeded,
            true,
            "Email login succeeded.",
            user.Id,
            AuthProvider.Email,
            normalizedEmail,
            ClientIp,
            cancellationToken);

        return Ok(await IssueTokenAsync(user, AuthProvider.Email, false, cancellationToken));
    }

    [HttpPost("telegram/request-code")]
    [EnableRateLimiting("AuthCodeRequests")]
    [ProducesResponseType(typeof(CodeDeliveryResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CodeDeliveryResponse>> RequestTelegramCode(
        RequestTelegramCodeRequest request,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(
            item => item.TelegramChatId == request.TelegramChatId,
            cancellationToken);

        if (user is null)
        {
            user = new ApplicationUser
            {
                TelegramChatId = request.TelegramChatId,
                TelegramUsername = request.TelegramUsername,
                AuthorizationLevel = AuthorizationLevel.User
            };
            dbContext.Users.Add(user);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            user.TelegramUsername = request.TelegramUsername ?? user.TelegramUsername;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var recipient = request.TelegramChatId.ToString(CultureInfo.InvariantCulture);
        var issuedCode = await authCodeService.IssueAsync(
            user,
            AuthProvider.Telegram,
            AuthCodePurpose.Login,
            recipient,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await auditService.RecordAsync(
            AuditEventType.CodeRequested,
            true,
            "Telegram login code requested.",
            user.Id,
            AuthProvider.Telegram,
            recipient,
            ClientIp,
            cancellationToken);

        var deliveryError = await TrySendTelegramCodeAsync(user, request.TelegramChatId, issuedCode.Code, issuedCode.ExpiresAt, cancellationToken);
        if (deliveryError is not null)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = deliveryError });
        }

        return Ok(new CodeDeliveryResponse(issuedCode.ChallengeId, issuedCode.ExpiresAt, "telegram"));
    }

    [HttpPost("telegram/verify")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyTelegramCode(
        VerifyTelegramCodeRequest request,
        CancellationToken cancellationToken)
    {
        var recipient = request.TelegramChatId.ToString(CultureInfo.InvariantCulture);
        var validation = await authCodeService.ValidateAsync(
            request.ChallengeId,
            AuthProvider.Telegram,
            AuthCodePurpose.Login,
            recipient,
            request.Code,
            cancellationToken);

        if (!validation.Succeeded || validation.User is null)
        {
            await auditService.RecordAsync(
                AuditEventType.LoginFailed,
                false,
                validation.Error ?? "Telegram login failed.",
                validation.User?.Id,
                AuthProvider.Telegram,
                recipient,
                ClientIp,
                cancellationToken);

            return BadRequest(new { error = validation.Error });
        }

        validation.User.LastLoginAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await auditService.RecordAsync(
            AuditEventType.LoginSucceeded,
            true,
            "Telegram login succeeded.",
            validation.User.Id,
            AuthProvider.Telegram,
            recipient,
            ClientIp,
            cancellationToken);

        return Ok(await IssueTokenAsync(validation.User, AuthProvider.Telegram, false, cancellationToken));
    }

    [HttpPost("2fa/telegram/verify")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyTelegramTwoFactor(
        VerifyTelegramCodeRequest request,
        CancellationToken cancellationToken)
    {
        var recipient = request.TelegramChatId.ToString(CultureInfo.InvariantCulture);
        var validation = await authCodeService.ValidateAsync(
            request.ChallengeId,
            AuthProvider.Telegram,
            AuthCodePurpose.TwoFactor,
            recipient,
            request.Code,
            cancellationToken);

        if (!validation.Succeeded || validation.User is null)
        {
            await auditService.RecordAsync(
                AuditEventType.LoginFailed,
                false,
                validation.Error ?? "Telegram 2FA failed.",
                validation.User?.Id,
                AuthProvider.Telegram,
                recipient,
                ClientIp,
                cancellationToken);

            return BadRequest(new { error = validation.Error });
        }

        validation.User.LastLoginAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await auditService.RecordAsync(
            AuditEventType.TwoFactorSucceeded,
            true,
            "Telegram 2FA succeeded.",
            validation.User.Id,
            AuthProvider.Telegram,
            recipient,
            ClientIp,
            cancellationToken);

        return Ok(await IssueTokenAsync(validation.User, AuthProvider.Email, true, cancellationToken));
    }

    [Authorize]
    [HttpPost("telegram/link/request-code")]
    [EnableRateLimiting("AuthCodeRequests")]
    [ProducesResponseType(typeof(CodeDeliveryResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestTelegramLinkCode(
        RequestTelegramLinkCodeRequest request,
        CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var ownerExists = await dbContext.Users.AnyAsync(
            item => item.TelegramChatId == request.TelegramChatId && item.Id != user.Id,
            cancellationToken);

        if (ownerExists)
        {
            return Conflict(new { error = "Telegram account is already linked to another user." });
        }

        var recipient = request.TelegramChatId.ToString(CultureInfo.InvariantCulture);
        var issuedCode = await authCodeService.IssueAsync(
            user,
            AuthProvider.Telegram,
            AuthCodePurpose.LinkTelegram,
            recipient,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await auditService.RecordAsync(
            AuditEventType.CodeRequested,
            true,
            "Telegram link code requested.",
            user.Id,
            AuthProvider.Telegram,
            recipient,
            ClientIp,
            cancellationToken);

        var deliveryError = await TrySendTelegramCodeAsync(user, request.TelegramChatId, issuedCode.Code, issuedCode.ExpiresAt, cancellationToken);
        if (deliveryError is not null)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = deliveryError });
        }

        return Ok(new CodeDeliveryResponse(issuedCode.ChallengeId, issuedCode.ExpiresAt, "telegram"));
    }

    [Authorize]
    [HttpPost("telegram/link/verify")]
    [ProducesResponseType(typeof(CurrentUserResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyTelegramLinkCode(
        VerifyTelegramLinkCodeRequest request,
        CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var recipient = request.TelegramChatId.ToString(CultureInfo.InvariantCulture);
        var validation = await authCodeService.ValidateAsync(
            request.ChallengeId,
            AuthProvider.Telegram,
            AuthCodePurpose.LinkTelegram,
            recipient,
            request.Code,
            cancellationToken);

        if (!validation.Succeeded || validation.User?.Id != user.Id)
        {
            return BadRequest(new { error = validation.Error ?? "Challenge belongs to another user." });
        }

        user.TelegramChatId = request.TelegramChatId;
        user.TelegramUsername = request.TelegramUsername;
        user.IsTelegramTwoFactorEnabled = request.EnableTwoFactor;
        if (user.AuthorizationLevel == AuthorizationLevel.Guest)
        {
            user.AuthorizationLevel = AuthorizationLevel.User;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await auditService.RecordAsync(
            AuditEventType.TelegramLinked,
            true,
            "Telegram account linked and 2FA setting updated.",
            user.Id,
            AuthProvider.Telegram,
            recipient,
            ClientIp,
            cancellationToken);

        return Ok(ToCurrentUserResponse(user));
    }

    [HttpPost("token/refresh")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshToken(
        RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var rotation = await refreshTokenService.RotateAsync(
            request.RefreshToken,
            ClientIp,
            UserAgent,
            cancellationToken);

        if (!rotation.Succeeded || rotation.User is null || rotation.RefreshToken is null)
        {
            await auditService.RecordAsync(
                AuditEventType.LoginFailed,
                false,
                rotation.Error ?? "Refresh token rotation failed.",
                null,
                null,
                null,
                ClientIp,
                cancellationToken);

            return BadRequest(new { error = rotation.Error });
        }

        var accessToken = jwtTokenService.CreateToken(rotation.User, rotation.AuthProvider, rotation.TwoFactorCompleted);
        await auditService.RecordAsync(
            AuditEventType.RefreshTokenRotated,
            true,
            "Refresh token rotated.",
            rotation.User.Id,
            rotation.AuthProvider,
            null,
            ClientIp,
            cancellationToken);

        return Ok(accessToken with
        {
            RefreshToken = rotation.RefreshToken.Token,
            RefreshTokenExpiresAt = rotation.RefreshToken.ExpiresAt
        });
    }

    [Authorize]
    [HttpPost("token/revoke")]
    [ProducesResponseType(typeof(RevokeRefreshTokenResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeRefreshToken(
        RevokeRefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var revoked = await refreshTokenService.RevokeAsync(request.RefreshToken, cancellationToken);
        var user = await GetCurrentUserAsync(cancellationToken);

        await auditService.RecordAsync(
            AuditEventType.RefreshTokenRevoked,
            revoked,
            revoked ? "Refresh token revoked." : "Refresh token revoke requested, but token was not active.",
            user?.Id,
            null,
            null,
            ClientIp,
            cancellationToken);

        return Ok(new RevokeRefreshTokenResponse(revoked));
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(CurrentUserResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        return user is null ? Unauthorized() : Ok(ToCurrentUserResponse(user));
    }

    private async Task<ApplicationUser?> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(idValue, out var userId)
            ? await dbContext.Users.FindAsync([userId], cancellationToken)
            : null;
    }

    private static CurrentUserResponse ToCurrentUserResponse(ApplicationUser user) =>
        new(
            user.Id,
            user.Email,
            user.TelegramChatId,
            user.TelegramUsername,
            user.AuthorizationLevel.ToString(),
            user.IsTelegramTwoFactorEnabled);

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    private string? UserAgent => Request.Headers.UserAgent.ToString();

    private async Task<TokenResponse> IssueTokenAsync(
        ApplicationUser user,
        AuthProvider provider,
        bool twoFactorCompleted,
        CancellationToken cancellationToken)
    {
        var accessToken = jwtTokenService.CreateToken(user, provider, twoFactorCompleted);
        var refreshToken = await refreshTokenService.IssueAsync(
            user,
            provider,
            twoFactorCompleted,
            ClientIp,
            UserAgent,
            cancellationToken);

        await auditService.RecordAsync(
            AuditEventType.RefreshTokenIssued,
            true,
            "Refresh token issued.",
            user.Id,
            provider,
            null,
            ClientIp,
            cancellationToken);

        return accessToken with
        {
            RefreshToken = refreshToken.Token,
            RefreshTokenExpiresAt = refreshToken.ExpiresAt
        };
    }

    private async Task<string?> TrySendEmailCodeAsync(
        ApplicationUser user,
        string email,
        string code,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendLoginCodeAsync(email, code, expiresAt, cancellationToken);
            await auditService.RecordAsync(
                AuditEventType.CodeDeliverySucceeded,
                true,
                "Email code delivery completed.",
                user.Id,
                AuthProvider.Email,
                NormalizeEmail(email),
                ClientIp,
                cancellationToken);

            return null;
        }
        catch (Exception)
        {
            await auditService.RecordAsync(
                AuditEventType.CodeDeliveryFailed,
                false,
                "Email code delivery failed.",
                user.Id,
                AuthProvider.Email,
                NormalizeEmail(email),
                ClientIp,
                cancellationToken);

            return "Email code delivery failed.";
        }
    }

    private async Task<string?> TrySendTelegramCodeAsync(
        ApplicationUser user,
        long chatId,
        string code,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var recipient = chatId.ToString(CultureInfo.InvariantCulture);

        try
        {
            await telegramSender.SendLoginCodeAsync(chatId, code, expiresAt, cancellationToken);
            await auditService.RecordAsync(
                AuditEventType.CodeDeliverySucceeded,
                true,
                "Telegram code delivery completed.",
                user.Id,
                AuthProvider.Telegram,
                recipient,
                ClientIp,
                cancellationToken);

            return null;
        }
        catch (Exception)
        {
            await auditService.RecordAsync(
                AuditEventType.CodeDeliveryFailed,
                false,
                "Telegram code delivery failed.",
                user.Id,
                AuthProvider.Telegram,
                recipient,
                ClientIp,
                cancellationToken);

            return "Telegram code delivery failed.";
        }
    }
}
