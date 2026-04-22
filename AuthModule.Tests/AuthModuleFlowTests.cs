using System.Net;
using System.Security.Claims;
using System.Text.Json;
using AuthModule.Contracts;
using AuthModule.Controllers;
using AuthModule.Data;
using AuthModule.Models;
using AuthModule.Options;
using AuthModule.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace AuthModule.Tests;

public sealed class AuthModuleFlowTests
{
    private const string RealTestEmail = "edcftiz2@gmail.com";
    private const long RealTestTelegramChatId = 1623003780;
    private const string RealTestTelegramUsername = "edcftiz2";

    [Fact]
    public async Task Email_login_then_telegram_2fa_flow_returns_expected_tokens()
    {
        await using var dbContext = CreateDbContext();
        var emailSender = new FakeEmailSender();
        var telegramSender = new FakeTelegramSender();
        var controller = CreateController(dbContext, emailSender, telegramSender);

        var emailChallenge = await RequestEmailCodeAsync(controller, RealTestEmail);

        Assert.Equal("email", emailChallenge.DeliveryChannel);
        Assert.NotEqual(Guid.Empty, emailChallenge.ChallengeId);
        Assert.Equal(RealTestEmail, emailSender.LastEmail);
        Assert.Matches(@"^\d{6}$", emailSender.LastCode);

        var firstLogin = await VerifyEmailCodeAsync(
            controller,
            emailChallenge.ChallengeId,
            RealTestEmail,
            emailSender.LastCode!);

        Assert.Equal("Bearer", firstLogin.TokenType);
        Assert.Equal("Guest", firstLogin.AuthorizationLevel);
        Assert.Equal("Email", firstLogin.AuthProvider);
        Assert.False(firstLogin.TwoFactorCompleted);
        Assert.False(string.IsNullOrWhiteSpace(firstLogin.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(firstLogin.RefreshToken));
        Assert.NotNull(firstLogin.RefreshTokenExpiresAt);

        var refreshedToken = await RefreshTokenAsync(controller, firstLogin.RefreshToken!);
        Assert.Equal(firstLogin.UserId, refreshedToken.UserId);
        Assert.NotEqual(firstLogin.AccessToken, refreshedToken.AccessToken);
        Assert.NotEqual(firstLogin.RefreshToken, refreshedToken.RefreshToken);

        SetAuthenticatedUser(controller, firstLogin.UserId);

        var linkChallenge = await RequestTelegramLinkCodeAsync(
            controller,
            RealTestTelegramChatId,
            RealTestTelegramUsername);

        Assert.Equal("telegram", linkChallenge.DeliveryChannel);
        Assert.Equal(RealTestTelegramChatId, telegramSender.LastChatId);
        Assert.Matches(@"^\d{6}$", telegramSender.LastCode);

        var linkedUser = await VerifyTelegramLinkCodeAsync(
            controller,
            linkChallenge.ChallengeId,
            RealTestTelegramChatId,
            RealTestTelegramUsername,
            telegramSender.LastCode!);

        Assert.Equal(firstLogin.UserId, linkedUser.UserId);
        Assert.Equal("User", linkedUser.AuthorizationLevel);
        Assert.True(linkedUser.TelegramTwoFactorEnabled);

        var secondEmailChallenge = await RequestEmailCodeAsync(controller, RealTestEmail);
        Assert.Equal(RealTestEmail, emailSender.LastEmail);

        var twoFactorRequired = await VerifyEmailCodeRequiresTwoFactorAsync(
            controller,
            secondEmailChallenge.ChallengeId,
            RealTestEmail,
            emailSender.LastCode!);

        Assert.True(twoFactorRequired.RequiresTwoFactor);
        Assert.Equal("telegram", twoFactorRequired.DeliveryChannel);
        Assert.Equal(RealTestTelegramChatId, telegramSender.LastChatId);
        Assert.Matches(@"^\d{6}$", telegramSender.LastCode);

        var secondFactorToken = await VerifyTelegramTwoFactorAsync(
            controller,
            twoFactorRequired.ChallengeId,
            RealTestTelegramChatId,
            telegramSender.LastCode!);

        Assert.Equal(firstLogin.UserId, secondFactorToken.UserId);
        Assert.Equal("User", secondFactorToken.AuthorizationLevel);
        Assert.Equal("Email", secondFactorToken.AuthProvider);
        Assert.True(secondFactorToken.TwoFactorCompleted);
        Assert.False(string.IsNullOrWhiteSpace(secondFactorToken.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(secondFactorToken.RefreshToken));

        var userInDatabase = await dbContext.Users.SingleAsync();
        Assert.Equal(RealTestEmail, userInDatabase.Email);
        Assert.Equal(RealTestTelegramChatId, userInDatabase.TelegramChatId);
        Assert.Equal(RealTestTelegramUsername, userInDatabase.TelegramUsername);
        Assert.True(userInDatabase.IsTelegramTwoFactorEnabled);

        var consumedCodes = await dbContext.AuthCodes.CountAsync(code => code.ConsumedAt != null);
        Assert.Equal(4, consumedCodes);

        var refreshTokens = await dbContext.RefreshTokens.ToListAsync();
        Assert.Equal(3, refreshTokens.Count);
        Assert.Single(refreshTokens.Where(token => token.RevokedAt != null));

        var auditEvents = await dbContext.AuditEvents.ToListAsync();
        Assert.Contains(auditEvents, auditEvent => auditEvent.Type == AuditEventType.LoginSucceeded);
        Assert.Contains(auditEvents, auditEvent => auditEvent.Type == AuditEventType.RefreshTokenRotated);
        Assert.Contains(auditEvents, auditEvent => auditEvent.Type == AuditEventType.TelegramLinked);
    }

    [Fact]
    public async Task Telegram_webhook_captures_chat_id_and_admin_can_change_authorization_level()
    {
        await using var dbContext = CreateDbContext();
        var auditService = new AuditService(dbContext);
        var telegramUpdateService = new TelegramUpdateService(
            dbContext,
            new HttpClient(),
            OptionsFactory.Create(new TelegramOptions()),
            new ConfigurationBuilder().Build(),
            auditService);

        using var update = JsonDocument.Parse(
            """
            {
              "update_id": 987654,
              "message": {
                "chat": {
                  "id": 1623003780,
                  "username": "edcftiz2",
                  "first_name": "Egor",
                  "last_name": "Test"
                }
              }
            }
            """);

        var chat = await telegramUpdateService.CaptureUpdateAsync(update.RootElement, CancellationToken.None);

        Assert.NotNull(chat);
        Assert.Equal(RealTestTelegramChatId, chat.ChatId);
        Assert.Equal(RealTestTelegramUsername, chat.Username);
        Assert.Equal(987654, chat.LastUpdateId);

        var user = new ApplicationUser
        {
            Email = RealTestEmail,
            NormalizedEmail = RealTestEmail.ToUpperInvariant(),
            AuthorizationLevel = AuthorizationLevel.Guest
        };
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var adminController = new AdminController(dbContext, auditService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Connection =
                    {
                        RemoteIpAddress = IPAddress.Loopback
                    }
                }
            }
        };

        var updateResult = await adminController.UpdateAuthorizationLevel(
            user.Id,
            new UpdateAuthorizationLevelRequest { AuthorizationLevel = "Admin" },
            CancellationToken.None);

        var adminUser = AssertOk<AdminUserResponse>(updateResult);

        Assert.Equal(user.Id, adminUser.UserId);
        Assert.Equal("Admin", adminUser.AuthorizationLevel);

        var auditEvents = await dbContext.AuditEvents.ToListAsync();
        Assert.Contains(auditEvents, auditEvent => auditEvent.Type == AuditEventType.TelegramChatCaptured);
        Assert.Contains(auditEvents, auditEvent => auditEvent.Type == AuditEventType.AuthorizationLevelChanged);
    }

    private static AuthDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase($"auth-module-test-{Guid.NewGuid()}")
            .Options;

        return new AuthDbContext(options);
    }

    private static AuthController CreateController(
        AuthDbContext dbContext,
        FakeEmailSender emailSender,
        FakeTelegramSender telegramSender)
    {
        var authCodeService = new AuthCodeService(
            dbContext,
            OptionsFactory.Create(new AuthCodeOptions
            {
                Length = 6,
                LifetimeMinutes = 10,
                MaxFailedAttempts = 5,
                HashPepper = "unit-test-pepper"
            }));

        var jwtTokenService = new JwtTokenService(
            OptionsFactory.Create(new JwtOptions
            {
                Issuer = "AuthModule.Tests",
                Audience = "AuthModule.Tests.Client",
                SigningKey = "unit-test-signing-key-with-more-than-32-bytes",
                AccessTokenMinutes = 30
            }));
        var refreshTokenService = new RefreshTokenService(
            dbContext,
            OptionsFactory.Create(new RefreshTokenOptions
            {
                LifetimeDays = 30,
                HashPepper = "unit-test-refresh-pepper"
            }));
        var auditService = new AuditService(dbContext);

        var controller = new AuthController(
            dbContext,
            authCodeService,
            emailSender,
            telegramSender,
            jwtTokenService,
            refreshTokenService,
            auditService);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                Connection =
                {
                    RemoteIpAddress = IPAddress.Loopback
                }
            }
        };

        return controller;
    }

    private static async Task<CodeDeliveryResponse> RequestEmailCodeAsync(AuthController controller, string email)
    {
        var response = await controller.RequestEmailCode(
            new RequestEmailCodeRequest { Email = email },
            CancellationToken.None);

        return AssertOk<CodeDeliveryResponse>(response.Result);
    }

    private static async Task<TokenResponse> VerifyEmailCodeAsync(
        AuthController controller,
        Guid challengeId,
        string email,
        string code)
    {
        var response = await controller.VerifyEmailCode(
            new VerifyEmailCodeRequest
            {
                ChallengeId = challengeId,
                Email = email,
                Code = code
            },
            CancellationToken.None);

        return AssertOk<TokenResponse>(response);
    }

    private static async Task<TokenResponse> RefreshTokenAsync(AuthController controller, string refreshToken)
    {
        var response = await controller.RefreshToken(
            new RefreshTokenRequest
            {
                RefreshToken = refreshToken
            },
            CancellationToken.None);

        return AssertOk<TokenResponse>(response);
    }

    private static async Task<TwoFactorRequiredResponse> VerifyEmailCodeRequiresTwoFactorAsync(
        AuthController controller,
        Guid challengeId,
        string email,
        string code)
    {
        var response = await controller.VerifyEmailCode(
            new VerifyEmailCodeRequest
            {
                ChallengeId = challengeId,
                Email = email,
                Code = code
            },
            CancellationToken.None);

        return AssertOk<TwoFactorRequiredResponse>(response);
    }

    private static async Task<CodeDeliveryResponse> RequestTelegramLinkCodeAsync(
        AuthController controller,
        long telegramChatId,
        string telegramUsername)
    {
        var response = await controller.RequestTelegramLinkCode(
            new RequestTelegramLinkCodeRequest
            {
                TelegramChatId = telegramChatId,
                TelegramUsername = telegramUsername
            },
            CancellationToken.None);

        return AssertOk<CodeDeliveryResponse>(response);
    }

    private static async Task<CurrentUserResponse> VerifyTelegramLinkCodeAsync(
        AuthController controller,
        Guid challengeId,
        long telegramChatId,
        string telegramUsername,
        string code)
    {
        var response = await controller.VerifyTelegramLinkCode(
            new VerifyTelegramLinkCodeRequest
            {
                ChallengeId = challengeId,
                TelegramChatId = telegramChatId,
                TelegramUsername = telegramUsername,
                Code = code,
                EnableTwoFactor = true
            },
            CancellationToken.None);

        return AssertOk<CurrentUserResponse>(response);
    }

    private static async Task<TokenResponse> VerifyTelegramTwoFactorAsync(
        AuthController controller,
        Guid challengeId,
        long telegramChatId,
        string code)
    {
        var response = await controller.VerifyTelegramTwoFactor(
            new VerifyTelegramCodeRequest
            {
                ChallengeId = challengeId,
                TelegramChatId = telegramChatId,
                Code = code
            },
            CancellationToken.None);

        return AssertOk<TokenResponse>(response);
    }

    private static void SetAuthenticatedUser(AuthController controller, Guid userId)
    {
        controller.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                    new Claim("auth_level", AuthorizationLevel.Guest.ToString())
                ],
                authenticationType: "UnitTest"));
    }

    private static T AssertOk<T>(IActionResult? actionResult)
    {
        var ok = Assert.IsType<OkObjectResult>(actionResult);
        return Assert.IsType<T>(ok.Value);
    }

    private sealed class FakeEmailSender : IEmailSender
    {
        public string? LastEmail { get; private set; }
        public string? LastCode { get; private set; }
        public DateTimeOffset? LastExpiresAt { get; private set; }

        public Task SendLoginCodeAsync(
            string email,
            string code,
            DateTimeOffset expiresAt,
            CancellationToken cancellationToken)
        {
            LastEmail = email;
            LastCode = code;
            LastExpiresAt = expiresAt;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTelegramSender : ITelegramSender
    {
        public long? LastChatId { get; private set; }
        public string? LastCode { get; private set; }
        public DateTimeOffset? LastExpiresAt { get; private set; }

        public Task SendLoginCodeAsync(
            long chatId,
            string code,
            DateTimeOffset expiresAt,
            CancellationToken cancellationToken)
        {
            LastChatId = chatId;
            LastCode = code;
            LastExpiresAt = expiresAt;
            return Task.CompletedTask;
        }
    }
}
