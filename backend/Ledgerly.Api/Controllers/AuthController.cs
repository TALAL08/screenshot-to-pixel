using Ledgerly.Api.Contracts;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Ledgerly.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController(AuthService auth) : ControllerBase
{
    [AllowAnonymous, HttpPost("login")] public Task<TokenResponse> Login(LoginRequest r) => auth.Login(r);
    [AllowAnonymous, HttpPost("refresh-token")] public Task<TokenResponse> Refresh(RefreshRequest r) => auth.Refresh(r.RefreshToken);
    [HttpPost("logout")] public async Task<IActionResult> Logout(RefreshRequest r) { await auth.Logout(r.RefreshToken); return NoContent(); }
}
