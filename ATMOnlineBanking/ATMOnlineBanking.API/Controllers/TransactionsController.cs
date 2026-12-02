using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ATMOnlineBanking.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireAuth]
public class TransactionsController : ControllerBase
{
    private readonly TransactionService _transactionService;

    public TransactionsController(TransactionService transactionService)
    {
        _transactionService = transactionService;
    }

    [HttpGet]
    public async Task<IActionResult> GetTransactions([FromQuery] TransactionQueryDto query)
    {
        var data = await _transactionService.GetUserTransactionsAsync(User.GetUserId(), query);
        return Ok(new { success = true, data });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetTransaction(int id)
    {
        var data = await _transactionService.GetTransactionByIdAsync(User.GetUserId(), User.IsAdmin(), id);
        return Ok(new { success = true, data });
    }
}
