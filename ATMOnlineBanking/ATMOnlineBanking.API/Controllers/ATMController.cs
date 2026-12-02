using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ATMOnlineBanking.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ATMController : ControllerBase
{
    private readonly AtmService _atmService;

    public ATMController(AtmService atmService)
    {
        _atmService = atmService;
    }

    [HttpGet("machines")]
    public async Task<IActionResult> GetMachines()
    {
        var data = await _atmService.GetMachinesAsync();
        return Ok(new { success = true, data });
    }

    [RequireAuth]
    [HttpGet("cards")]
    public async Task<IActionResult> GetMyCards()
    {
        var data = await _atmService.GetUserCardsAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [HttpPost("insert-card")]
    public async Task<IActionResult> InsertCard([FromBody] AtmInsertCardRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.InsertCardAsync(req, ip);
        return Ok(new { success = true, message = data.Message, data });
    }

    [HttpPost("verify-card")]
    public async Task<IActionResult> VerifyCard([FromBody] AtmVerifyCardRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.VerifyCardAsync(req, ip);
        return Ok(new { success = true, message = "Xác thực thẻ ATM thành công.", data });
    }

    [HttpPost("eject-card")]
    public async Task<IActionResult> EjectCard([FromBody] AtmEjectCardRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.EjectCardAsync(req, ip);
        return Ok(new { success = true, message = data.Message, data });
    }

    [HttpPost("inquiry")]
    public async Task<IActionResult> Inquiry([FromBody] AtmInquiryRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.InquiryAtAtmAsync(req, ip);
        return Ok(new { success = true, message = data.Message, data });
    }

    [HttpPost("withdraw")]
    public async Task<IActionResult> Withdraw([FromBody] AtmWithdrawRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.WithdrawAsync(req, ip);
        return Ok(new { success = true, message = data.Message, data });
    }

    [HttpPost("deposit")]
    public async Task<IActionResult> Deposit([FromBody] AtmDepositRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.DepositAsync(req, ip);
        return Ok(new { success = true, message = data.Message, data });
    }

    [HttpPost("transfer")]
    public async Task<IActionResult> Transfer([FromBody] AtmTransferRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _atmService.TransferAtAtmAsync(req, ip);
        return Ok(new { success = true, message = data.Message, data });
    }

    [HttpPost("change-pin")]
    public async Task<IActionResult> ChangePin([FromBody] AtmChangePinRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _atmService.ChangePinAsync(req, ip);
        return Ok(new { success = true, message = "Đổi mã PIN thẻ ATM thành công." });
    }
}
