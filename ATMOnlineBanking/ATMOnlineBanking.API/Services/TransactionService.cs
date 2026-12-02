using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

public class TransactionService
{
    private readonly AppDbContext _db;

    public TransactionService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResultDto<TransactionDto>> GetUserTransactionsAsync(int userId, TransactionQueryDto query)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var q = _db.Transactions
            .Include(t => t.Account)
            .Include(t => t.AtmMachine)
            .Where(t => t.Account.UserId == userId)
            .AsQueryable();

        if (query.AccountId.HasValue)
            q = q.Where(t => t.AccountId == query.AccountId.Value);

        if (!string.IsNullOrWhiteSpace(query.Type))
            q = q.Where(t => t.Type == query.Type);

        if (!string.IsNullOrWhiteSpace(query.Channel))
            q = q.Where(t => t.Channel == query.Channel);

        if (query.FromDate.HasValue)
            q = q.Where(t => t.CreatedAt >= query.FromDate.Value.Date);

        if (query.ToDate.HasValue)
            q = q.Where(t => t.CreatedAt < query.ToDate.Value.Date.AddDays(1));

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            q = q.Where(t =>
                t.ReferenceCode.Contains(term) ||
                t.Description.Contains(term) ||
                (t.RelatedAccountNumber != null && t.RelatedAccountNumber.Contains(term)));
        }

        var totalCount = await q.CountAsync();
        var items = await q
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TransactionDto
            {
                Id = t.Id,
                ReferenceCode = t.ReferenceCode,
                IdempotencyKey = t.IdempotencyKey,
                AccountId = t.AccountId,
                AccountNumber = t.Account.AccountNumber,
                RelatedAccountNumber = t.RelatedAccountNumber,
                AtmMachineCode = t.AtmMachine != null ? t.AtmMachine.MachineCode : null,
                AtmLocation = t.AtmMachine != null ? t.AtmMachine.Location : null,
                Type = t.Type,
                Amount = t.Amount,
                BalanceAfter = t.BalanceAfter,
                Channel = t.Channel,
                AuthMethod = t.AuthMethod,
                Description = t.Description,
                Status = t.Status,
                CreatedAt = t.CreatedAt
            })
            .ToListAsync();

        return new PagedResultDto<TransactionDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<TransactionDto> GetTransactionByIdAsync(int userId, bool isAdmin, int id)
    {
        var t = await _db.Transactions
            .Include(x => x.Account)
            .Include(x => x.AtmMachine)
            .FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new ApiException("Không tìm thấy giao dịch.", StatusCodes.Status404NotFound);

        if (!isAdmin && t.Account.UserId != userId)
            throw new ApiException("Bạn không có quyền xem giao dịch này.", StatusCodes.Status403Forbidden);

        return new TransactionDto
        {
            Id = t.Id,
            ReferenceCode = t.ReferenceCode,
            IdempotencyKey = t.IdempotencyKey,
            AccountId = t.AccountId,
            AccountNumber = t.Account.AccountNumber,
            RelatedAccountNumber = t.RelatedAccountNumber,
            AtmMachineCode = t.AtmMachine?.MachineCode,
            AtmLocation = t.AtmMachine?.Location,
            Type = t.Type,
            Amount = t.Amount,
            BalanceAfter = t.BalanceAfter,
            Channel = t.Channel,
            AuthMethod = t.AuthMethod,
            Description = t.Description,
            Status = t.Status,
            CreatedAt = t.CreatedAt
        };
    }
}
