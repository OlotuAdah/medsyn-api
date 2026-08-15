using MedSync.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedSync.Api.Controllers;

[ApiController, Route("api/v1/auth")]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    [HttpPost("patients/register"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<TokenResponse>> Register(RegisterPatientRequest request, CancellationToken ct) => Ok(await auth.RegisterPatientAsync(request, ct));
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request, CancellationToken ct) => Ok(await auth.LoginAsync(request, ct));
    [HttpPost("refresh"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<TokenResponse>> Refresh(RefreshRequest request, CancellationToken ct) => Ok(await auth.RefreshAsync(request, ct));
    [HttpPost("logout"), AllowAnonymous]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct) { await auth.LogoutAsync(request, ct); return NoContent(); }
    [HttpPut("password"), Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct) { await auth.ChangePasswordAsync(request, ct); return NoContent(); }
    [HttpGet("me"), Authorize]
    public async Task<ActionResult<UserProfile>> Me(CancellationToken ct) => Ok(await auth.GetProfileAsync(ct));
}
