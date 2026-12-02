using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ATMOnlineBanking.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly EkycBiometricService _ekycService;

    public AuthController(AuthService authService, EkycBiometricService ekycService)
    {
        _authService = authService;
        _ekycService = ekycService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _authService.RegisterAsync(req, ip);
        return Ok(new { success = true, message = "Đăng ký tài khoản thành công.", data });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _authService.LoginAsync(req, ip);
        return Ok(new { success = true, message = "Đăng nhập thành công.", data });
    }

    [RequireAuth]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var data = await _authService.GetProfileAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [RequireAuth]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _authService.ChangePasswordAsync(User.GetUserId(), req, ip);
        return Ok(new { success = true, message = "Đổi mật khẩu thành công." });
    }

    [RequireAuth]
    [HttpPost("biometric-verify")]
    public async Task<IActionResult> VerifyBiometric([FromBody] BiometricVerifyRequest? req = null)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _ekycService.VerifyFaceAgainstCccdAsync(User.GetUserId(), req?.LivenessCheckCode, ip);
        return Ok(new { success = true, message = $"Đối chiếu sinh trắc học eKYC thành công (độ khớp {data.MatchScore}%).", data });
    }

    [RequireAuth]
    [HttpGet("devices")]
    public async Task<IActionResult> GetDevices()
    {
        var data = await _authService.GetUserDevicesAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [RequireAuth]
    [HttpPost("devices/{id:int}/revoke")]
    public async Task<IActionResult> RevokeDevice(int id)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _authService.RevokeDeviceAsync(User.GetUserId(), id, ip);
        return Ok(new { success = true, message = "Đã thu hồi độ tin cậy thiết bị. Lần giao dịch tới trên thiết bị này sẽ yêu cầu Sinh trắc học theo QĐ 2345." });
    }
}
