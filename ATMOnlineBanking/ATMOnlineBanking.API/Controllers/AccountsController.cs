using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ATMOnlineBanking.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireAuth]
public class AccountsController : ControllerBase
{
    private readonly AccountService _accountService;

    public AccountsController(AccountService accountService)
    {
        _accountService = accountService;
    }

    [HttpGet]
    public async Task<IActionResult> GetMyAccounts()
    {
        var data = await _accountService.GetUserAccountsAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetAccount(int id)
    {
        var data = await _accountService.GetAccountByIdAsync(User.GetUserId(), User.IsAdmin(), id);
        return Ok(new { success = true, data });
    }

    [HttpPost]
    public async Task<IActionResult> CreateAccount([FromBody] CreateAccountRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _accountService.CreateAccountAsync(User.GetUserId(), req, ip);
        return Ok(new { success = true, message = "Mở tài khoản ngân hàng thành công.", data });
    }

    [HttpGet("lookup")]
    public async Task<IActionResult> Lookup([FromQuery] string accountNumber)
    {
        var data = await _accountService.LookupAccountAsync(accountNumber);
        return Ok(new { success = true, data });
    }

    [HttpPost("{id:int}/deposit")]
    public async Task<IActionResult> Deposit(int id, [FromBody] DepositRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _accountService.DepositOnlineAsync(User.GetUserId(), id, req, ip);
        return Ok(new { success = true, message = "Nạp tiền thành công.", data });
    }

    [HttpPatch("{id:int}/limits")]
    public async Task<IActionResult> UpdateLimits(int id, [FromBody] UpdateLimitsRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _accountService.UpdateLimitsAsync(User.GetUserId(), id, req, ip);
        return Ok(new { success = true, message = "Cập nhật hạn mức thành công.", data });
    }

    [HttpPost("cards/{cardId:int}/emergency-lock")]
    public async Task<IActionResult> EmergencyLockCard(int cardId)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _accountService.EmergencyLockCardAsync(User.GetUserId(), cardId, ip);
        return Ok(new { success = true, message = "Đã khóa thẻ ATM khẩn cấp thành công." });
    }

    [HttpGet("beneficiaries")]
    public async Task<IActionResult> GetBeneficiaries()
    {
        var data = await _accountService.GetBeneficiariesAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [HttpPost("beneficiaries")]
    public async Task<IActionResult> AddBeneficiary([FromBody] CreateBeneficiaryRequest req)
    {
        var data = await _accountService.AddBeneficiaryAsync(User.GetUserId(), req);
        return Ok(new { success = true, message = "Đã lưu vào danh bạ thụ hưởng.", data });
    }

    [HttpDelete("beneficiaries/{id:int}")]
    public async Task<IActionResult> DeleteBeneficiary(int id)
    {
        await _accountService.DeleteBeneficiaryAsync(User.GetUserId(), id);
        return Ok(new { success = true, message = "Đã xóa khỏi danh bạ." });
    }

    [HttpGet("savings")]
    public async Task<IActionResult> GetSavings()
    {
        var data = await _accountService.GetSavingsAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [HttpPost("savings")]
    public async Task<IActionResult> OpenSavings([FromBody] OpenSavingsRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _accountService.OpenSavingsAsync(User.GetUserId(), req, ip);
        return Ok(new { success = true, message = "Mở sổ tiết kiệm trực tuyến thành công.", data });
    }

    [HttpPost("savings/{id:int}/settle")]
    public async Task<IActionResult> SettleSavings(int id)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _accountService.SettleSavingsAsync(User.GetUserId(), id, ip);
        return Ok(new { success = true, message = "Tất toán sổ tiết kiệm thành công.", data });
    }
}
