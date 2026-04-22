using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AuthModule.Controllers;

[ApiController]
[Route("api/secure")]
public sealed class SecureController : ControllerBase
{
    [Authorize]
    [HttpGet("guest")]
    public IActionResult Guest() =>
        Ok(new { message = "Any valid JWT token can access this endpoint." });

    [Authorize(Policy = "UserLevel")]
    [HttpGet("user")]
    public IActionResult UserLevel() =>
        Ok(new { message = "Only User and Admin authorization levels can access this endpoint." });

    [Authorize(Policy = "TwoFactorConfirmed")]
    [HttpGet("two-factor")]
    public IActionResult TwoFactor() =>
        Ok(new { message = "Only tokens with completed two-factor authentication can access this endpoint." });

    [Authorize(Roles = "Admin")]
    [HttpGet("admin")]
    public IActionResult Admin() =>
        Ok(new { message = "Only Admin authorization level can access this endpoint." });
}
