using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ATMOnlineBanking.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireAuth]
public class TransfersController : ControllerBase
{
    private readonly TransferService _transferService;

    public TransfersController(TransferService transferService)
    {
        _transferService = transferService;
    }

    [HttpGet("interbank-lookup")]
    public IActionResult LookupInterbank([FromQuery] string bankCode, [FromQuery] string accountNumber)
    {
        var data = _transferService.LookupInterbankAccount(bankCode, accountNumber);
        return Ok(new { success = true, data });
    }

    [HttpPost("check-auth-method")]
    public async Task<IActionResult> CheckAuthMethod([FromBody] AuthMethodEvaluationRequest req)
    {
        var data = await _transferService.EvaluateAuthMethodAsync(User.GetUserId(), req);
        return Ok(new { success = true, data });
    }

    [HttpPost]
    public async Task<IActionResult> CreateTransfer([FromBody] CreateTransferRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _transferService.CreateTransferAsync(User.GetUserId(), req, ip);
        return Ok(new { success = true, message = "Chuyển khoản thành công.", data });
    }

    [HttpGet]
    public async Task<IActionResult> GetMyTransfers()
    {
        var data = await _transferService.GetUserTransfersAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }

    [HttpPost("bill-payments")]
    public async Task<IActionResult> PayBill([FromBody] CreateBillPaymentRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var data = await _transferService.PayBillAsync(User.GetUserId(), req, ip);
        return Ok(new { success = true, message = "Thanh toán hóa đơn thành công.", data });
    }

    [HttpGet("bill-payments")]
    public async Task<IActionResult> GetMyBillPayments()
    {
        var data = await _transferService.GetUserBillPaymentsAsync(User.GetUserId());
        return Ok(new { success = true, data });
    }
}
