using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ATMOnlineBanking.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireAuth(Role = "Admin,Operator,BankStaff")]
public class AdminController : ControllerBase
{
    private readonly AdminService _adminService;

    public AdminController(AdminService adminService)
    {
        _adminService = adminService;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var data = await _adminService.GetDashboardAsync();
        return Ok(new { success = true, data });
    }

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers()
    {
        var data = await _adminService.GetUsersAsync();
        return Ok(new { success = true, data });
    }

    [RequireAuth(Role = "Admin,BankStaff")]
    [HttpPatch("users/{id:int}/status")]
    public async Task<IActionResult> UpdateUserStatus(int id, [FromBody] UpdateStatusRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _adminService.UpdateUserStatusAsync(User.GetUserId(), id, req.Status, ip);
        return Ok(new { success = true, message = "Cập nhật trạng thái người dùng thành công." });
    }

    [RequireAuth(Role = "Admin,BankStaff")]
    [HttpPatch("accounts/{id:int}/status")]
    public async Task<IActionResult> UpdateAccountStatus(int id, [FromBody] UpdateStatusRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _adminService.UpdateAccountStatusAsync(User.GetUserId(), id, req.Status, ip);
        return Ok(new { success = true, message = "Cập nhật trạng thái tài khoản thành công." });
    }

    [RequireAuth(Role = "Admin,Operator,BankStaff")]
    [HttpPatch("cards/{id:int}/unlock")]
    public async Task<IActionResult> UnlockCard(int id)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _adminService.UnlockCardAsync(User.GetUserId(), id, ip);
        return Ok(new { success = true, message = "Mở khóa / cấp trả thẻ ATM thành công." });
    }

    [HttpGet("atm-machines")]
    public async Task<IActionResult> GetAtmMachines([FromServices] AtmService atmService)
    {
        var data = await atmService.GetMachinesAsync();
        return Ok(new { success = true, data });
    }

    [RequireAuth(Role = "Admin")]
    [HttpPost("atm-machines")]
    public async Task<IActionResult> CreateAtmMachine([FromBody] CreateAtmMachineRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _adminService.CreateAtmMachineAsync(User.GetUserId(), req, ip);
        return Ok(new { success = true, message = "Thêm máy ATM mới thành công.", data });
    }

    [RequireAuth(Role = "Admin,Operator")]
    [HttpPost("atm-machines/{id:int}/replenish")]
    public async Task<IActionResult> ReplenishAtm(int id, [FromBody] ReplenishAtmRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _adminService.ReplenishAtmAsync(User.GetUserId(), id, req, ip);
        return Ok(new { success = true, message = "Tiếp quỹ máy ATM thành công.", data });
    }

    [RequireAuth(Role = "Admin,Operator")]
    [HttpPatch("atm-machines/{id:int}/status")]
    public async Task<IActionResult> UpdateAtmStatus(int id, [FromBody] UpdateStatusRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _adminService.UpdateAtmStatusAsync(User.GetUserId(), id, req.Status, ip);
        return Ok(new { success = true, message = "Cập nhật trạng thái máy ATM thành công.", data });
    }

    [RequireAuth(Role = "Admin,Operator")]
    [HttpPost("atm-machines/{id:int}/reconcile")]
    public async Task<IActionResult> ReconcileAtm(
        int id,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReconcileAtmRequest? req = null)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _adminService.ReconcileAtmAsync(User.GetUserId(), id, req, ip);
        return Ok(new { success = true, message = $"Đối soát cuối ngày hoàn tất ({data.Status}).", data });
    }

    [HttpGet("reconciliations")]
    public async Task<IActionResult> GetReconciliations()
    {
        var data = await _adminService.GetReconciliationsAsync();
        return Ok(new { success = true, data });
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> GetAllTransactions([FromQuery] int limit = 100)
    {
        var data = await _adminService.GetAllTransactionsAsync(limit);
        return Ok(new { success = true, data });
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] int limit = 100)
    {
        var data = await _adminService.GetAuditLogsAsync(limit);
        return Ok(new { success = true, data });
    }
}
