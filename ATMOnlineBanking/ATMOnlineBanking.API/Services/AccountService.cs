using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

public class AccountService
{
    private readonly AppDbContext _db;
    private readonly AuthService _authService;

    public AccountService(AppDbContext db, AuthService authService)
    {
        _db = db;
        _authService = authService;
    }

    public async Task<List<BankAccountDto>> GetUserAccountsAsync(int userId)
    {
        var accounts = await _db.BankAccounts
            .Include(a => a.AtmCards)
            .Where(a => a.UserId == userId)
            .OrderBy(a => a.Id)
            .ToListAsync();

        return accounts.Select(MapAccount).ToList();
    }

    public async Task<BankAccountDto> GetAccountByIdAsync(int userId, bool isAdmin, int accountId)
    {
        var account = await _db.BankAccounts
            .Include(a => a.AtmCards)
            .FirstOrDefaultAsync(a => a.Id == accountId)
            ?? throw new ApiException("Không tìm thấy tài khoản ngân hàng.", StatusCodes.Status404NotFound);

        if (!isAdmin && account.UserId != userId)
            throw new ApiException("Bạn không có quyền truy cập tài khoản này.", StatusCodes.Status403Forbidden);

        return MapAccount(account);
    }

    public async Task<BankAccountDto> CreateAccountAsync(int userId, CreateAccountRequest req, string? ipAddress)
    {
        var type = req.AccountType.Trim();
        if (type != "Checking" && type != "Savings")
            throw new ApiException("Loại tài khoản phải là Checking hoặc Savings.");

        var count = await _db.BankAccounts.CountAsync(a => a.UserId == userId);
        if (count >= 5)
            throw new ApiException("Mỗi khách hàng chỉ được mở tối đa 5 tài khoản.");

        await using var tx = await _db.Database.BeginTransactionAsync();

        var accountNumber = await _authService.GenerateUniqueAccountNumberAsync();
        var account = new BankAccount
        {
            UserId = userId,
            AccountNumber = accountNumber,
            AccountType = type,
            Balance = 0m,
            DailyTransferLimit = type == "Savings" ? 50_000_000m : 100_000_000m,
            DailyWithdrawalLimit = type == "Savings" ? 10_000_000m : 20_000_000m,
            Status = "Active"
        };

        _db.BankAccounts.Add(account);
        await _db.SaveChangesAsync();

        if (type == "Checking")
        {
            var cardNumber = await _authService.GenerateUniqueCardNumberAsync();
            _db.AtmCards.Add(new AtmCard
            {
                AccountId = account.Id,
                CardNumber = cardNumber,
                PinHash = SecurityHelper.HashSecret(req.Pin),
                Status = "Active",
                IssuedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddYears(5)
            });
        }

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "OPEN_ACCOUNT",
            Detail = $"Mở tài khoản {type} số {accountNumber}",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return await GetAccountByIdAsync(userId, false, account.Id);
    }

    public async Task<AccountLookupDto> LookupAccountAsync(string accountNumber)
    {
        var clean = accountNumber.Trim();
        var account = await _db.BankAccounts
            .Include(a => a.User)
            .FirstOrDefaultAsync(a => a.AccountNumber == clean)
            ?? throw new ApiException("Không tìm thấy số tài khoản này.", StatusCodes.Status404NotFound);

        return new AccountLookupDto
        {
            AccountNumber = account.AccountNumber,
            AccountType = account.AccountType,
            OwnerFullName = account.User.FullName,
            Status = account.Status
        };
    }

    public async Task<TransactionDto> DepositOnlineAsync(int userId, int accountId, DepositRequest req, string? ipAddress)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();

        var account = await _db.BankAccounts.FirstOrDefaultAsync(a => a.Id == accountId)
            ?? throw new ApiException("Không tìm thấy tài khoản.", StatusCodes.Status404NotFound);

        if (account.UserId != userId)
            throw new ApiException("Bạn không có quyền nạp tiền vào tài khoản này.", StatusCodes.Status403Forbidden);

        if (account.Status != "Active")
            throw new ApiException("Tài khoản không ở trạng thái hoạt động.");

        account.Balance += req.Amount;

        var transaction = new Transaction
        {
            ReferenceCode = SecurityHelper.GenerateCode("DEP"),
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            AccountId = account.Id,
            Type = "Deposit",
            Amount = req.Amount,
            BalanceAfter = account.Balance,
            Channel = "Online",
            AuthMethod = "System",
            Description = string.IsNullOrWhiteSpace(req.Description)
                ? "Nạp tiền trực tuyến vào tài khoản"
                : req.Description.Trim(),
            Status = "Success"
        };

        _db.Transactions.Add(transaction);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "ONLINE_DEPOSIT",
            Detail = $"Nạp {req.Amount:N0} VND vào STK {account.AccountNumber}",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return new TransactionDto
        {
            Id = transaction.Id,
            ReferenceCode = transaction.ReferenceCode,
            AccountId = account.Id,
            AccountNumber = account.AccountNumber,
            Type = transaction.Type,
            Amount = transaction.Amount,
            BalanceAfter = transaction.BalanceAfter,
            Channel = transaction.Channel,
            AuthMethod = transaction.AuthMethod,
            Description = transaction.Description,
            Status = transaction.Status,
            CreatedAt = transaction.CreatedAt
        };
    }

    public async Task<BankAccountDto> UpdateLimitsAsync(int userId, int accountId, UpdateLimitsRequest req, string? ipAddress = null)
    {
        var account = await _db.BankAccounts.Include(a => a.AtmCards).FirstOrDefaultAsync(a => a.Id == accountId)
            ?? throw new ApiException("Không tìm thấy tài khoản.", StatusCodes.Status404NotFound);

        if (account.UserId != userId)
            throw new ApiException("Bạn không có quyền chỉnh sửa tài khoản này.", StatusCodes.Status403Forbidden);

        account.DailyTransferLimit = req.DailyTransferLimit;
        account.DailyWithdrawalLimit = req.DailyWithdrawalLimit;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "UPDATE_LIMITS",
            Detail = $"Cập nhật hạn mức STK {account.AccountNumber}: CK {req.DailyTransferLimit:N0}/ngày, Rút ATM {req.DailyWithdrawalLimit:N0}/ngày",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();

        return MapAccount(account);
    }

    // Khóa thẻ khẩn cấp (Khách hàng tự khóa khi mất thẻ)
    public async Task EmergencyLockCardAsync(int userId, int cardId, string? ipAddress)
    {
        var card = await _db.AtmCards
            .Include(c => c.Account)
            .FirstOrDefaultAsync(c => c.Id == cardId)
            ?? throw new ApiException("Không tìm thấy thẻ ATM.", StatusCodes.Status404NotFound);

        if (card.Account.UserId != userId)
            throw new ApiException("Bạn không có quyền khóa thẻ này.", StatusCodes.Status403Forbidden);

        card.Status = "Locked";
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "EMERGENCY_LOCK_CARD",
            Detail = $"Khách hàng khóa thẻ khẩn cấp {SecurityHelper.MaskCardNumber(card.CardNumber)}",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();
    }

    // Danh bạ thụ hưởng
    public async Task<List<BeneficiaryDto>> GetBeneficiariesAsync(int userId)
    {
        return await _db.Beneficiaries
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new BeneficiaryDto
            {
                Id = b.Id,
                Nickname = b.Nickname,
                BeneficiaryAccountNumber = b.BeneficiaryAccountNumber,
                BeneficiaryName = b.BeneficiaryName,
                BankName = b.BankName
            })
            .ToListAsync();
    }

    public async Task<BeneficiaryDto> AddBeneficiaryAsync(int userId, CreateBeneficiaryRequest req)
    {
        var accNo = req.BeneficiaryAccountNumber.Trim();
        var bank = string.IsNullOrWhiteSpace(req.BankName) ? "NovaBank" : req.BankName.Trim();

        if (await _db.Beneficiaries.AnyAsync(b => b.UserId == userId && b.BeneficiaryAccountNumber == accNo && b.BankName == bank))
            throw new ApiException("Người thụ hưởng này đã có trong danh bạ.", StatusCodes.Status409Conflict);

        var entity = new Beneficiary
        {
            UserId = userId,
            Nickname = req.Nickname.Trim(),
            BeneficiaryAccountNumber = accNo,
            BeneficiaryName = req.BeneficiaryName.Trim(),
            BankName = bank
        };

        _db.Beneficiaries.Add(entity);
        await _db.SaveChangesAsync();

        return new BeneficiaryDto
        {
            Id = entity.Id,
            Nickname = entity.Nickname,
            BeneficiaryAccountNumber = entity.BeneficiaryAccountNumber,
            BeneficiaryName = entity.BeneficiaryName,
            BankName = entity.BankName
        };
    }

    public async Task DeleteBeneficiaryAsync(int userId, int id)
    {
        var entity = await _db.Beneficiaries.FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId)
            ?? throw new ApiException("Không tìm thấy người thụ hưởng.", StatusCodes.Status404NotFound);
        _db.Beneficiaries.Remove(entity);
        await _db.SaveChangesAsync();
    }

    // Sổ tiết kiệm trực tuyến
    public async Task<List<SavingsDepositDto>> GetSavingsAsync(int userId)
    {
        return await _db.SavingsDeposits
            .Include(s => s.SourceAccount)
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.OpenedAt)
            .Select(s => new SavingsDepositDto
            {
                Id = s.Id,
                SavingsCode = s.SavingsCode,
                SourceAccountId = s.SourceAccountId,
                SourceAccountNumber = s.SourceAccount.AccountNumber,
                PrincipalAmount = s.PrincipalAmount,
                InterestRate = s.InterestRate,
                TermMonths = s.TermMonths,
                OpenedAt = s.OpenedAt,
                MaturityDate = s.MaturityDate,
                SettledAmount = s.SettledAmount,
                SettledAt = s.SettledAt,
                Status = s.Status
            })
            .ToListAsync();
    }

    public async Task<SavingsDepositDto> OpenSavingsAsync(int userId, OpenSavingsRequest req, string? ipAddress)
    {
        var rate = req.TermMonths switch
        {
            1 => 4.20m,
            3 => 4.80m,
            6 => 5.80m,
            12 => 6.60m,
            _ => throw new ApiException("Kỳ hạn tiết kiệm hỗ trợ: 1, 3, 6 hoặc 12 tháng.")
        };

        await using var tx = await _db.Database.BeginTransactionAsync();

        var source = await _db.BankAccounts.FirstOrDefaultAsync(a => a.Id == req.SourceAccountId && a.UserId == userId)
            ?? throw new ApiException("Không tìm thấy tài khoản nguồn.", StatusCodes.Status404NotFound);

        if (source.Status != "Active")
            throw new ApiException("Tài khoản nguồn không ở trạng thái hoạt động.");

        if (source.Balance < req.PrincipalAmount)
            throw new ApiException("Số dư tài khoản nguồn không đủ để mở sổ tiết kiệm.");

        source.Balance -= req.PrincipalAmount;
        var code = SecurityHelper.GenerateCode("SAV");
        var deposit = new SavingsDeposit
        {
            UserId = userId,
            SourceAccountId = source.Id,
            SavingsCode = code,
            PrincipalAmount = req.PrincipalAmount,
            InterestRate = rate,
            TermMonths = req.TermMonths,
            OpenedAt = DateTime.UtcNow,
            MaturityDate = DateTime.UtcNow.AddMonths(req.TermMonths),
            Status = "Active"
        };

        _db.SavingsDeposits.Add(deposit);
        _db.Transactions.Add(new Transaction
        {
            ReferenceCode = SecurityHelper.GenerateCode("SAVOUT"),
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            AccountId = source.Id,
            Type = "Withdraw",
            Amount = req.PrincipalAmount,
            BalanceAfter = source.Balance,
            Channel = "Online",
            AuthMethod = "System",
            Description = $"Mở sổ tiết kiệm {code} kỳ hạn {req.TermMonths} tháng ({rate}%/năm)",
            Status = "Success"
        });

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "OPEN_SAVINGS",
            Detail = $"Mở sổ tiết kiệm {code} số tiền {req.PrincipalAmount:N0} VND ({req.TermMonths} tháng)",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return new SavingsDepositDto
        {
            Id = deposit.Id,
            SavingsCode = deposit.SavingsCode,
            SourceAccountId = deposit.SourceAccountId,
            SourceAccountNumber = source.AccountNumber,
            PrincipalAmount = deposit.PrincipalAmount,
            InterestRate = deposit.InterestRate,
            TermMonths = deposit.TermMonths,
            OpenedAt = deposit.OpenedAt,
            MaturityDate = deposit.MaturityDate,
            Status = deposit.Status
        };
    }

    public async Task<SavingsDepositDto> SettleSavingsAsync(int userId, int savingsId, string? ipAddress)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();

        var deposit = await _db.SavingsDeposits
            .Include(s => s.SourceAccount)
            .FirstOrDefaultAsync(s => s.Id == savingsId && s.UserId == userId)
            ?? throw new ApiException("Không tìm thấy sổ tiết kiệm.", StatusCodes.Status404NotFound);

        if (deposit.Status != "Active")
            throw new ApiException("Sổ tiết kiệm đã được tất toán trước đó.");

        var isMatured = DateTime.UtcNow >= deposit.MaturityDate;
        var effectiveRate = isMatured ? deposit.InterestRate : 0.50m; // Rút trước hạn hưởng lãi không kỳ hạn 0.5%/năm
        var daysHeld = Math.Max(1, (int)(DateTime.UtcNow - deposit.OpenedAt).TotalDays);
        var interest = Math.Round(deposit.PrincipalAmount * (effectiveRate / 100m) * (daysHeld / 365m), 0);
        var settledAmount = deposit.PrincipalAmount + interest;

        deposit.SourceAccount.Balance += settledAmount;
        deposit.SettledAmount = settledAmount;
        deposit.SettledAt = DateTime.UtcNow;
        deposit.Status = "Settled";

        _db.Transactions.Add(new Transaction
        {
            ReferenceCode = SecurityHelper.GenerateCode("SAVIN"),
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            AccountId = deposit.SourceAccountId,
            Type = "Deposit",
            Amount = settledAmount,
            BalanceAfter = deposit.SourceAccount.Balance,
            Channel = "Online",
            AuthMethod = "System",
            Description = $"Tất toán sổ tiết kiệm {deposit.SavingsCode} (Gốc + Lãi {interest:N0} VND)",
            Status = "Success"
        });

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "SETTLE_SAVINGS",
            Detail = $"Tất toán sổ {deposit.SavingsCode} nhận {settledAmount:N0} VND",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return new SavingsDepositDto
        {
            Id = deposit.Id,
            SavingsCode = deposit.SavingsCode,
            SourceAccountId = deposit.SourceAccountId,
            SourceAccountNumber = deposit.SourceAccount.AccountNumber,
            PrincipalAmount = deposit.PrincipalAmount,
            InterestRate = deposit.InterestRate,
            TermMonths = deposit.TermMonths,
            OpenedAt = deposit.OpenedAt,
            MaturityDate = deposit.MaturityDate,
            SettledAmount = deposit.SettledAmount,
            SettledAt = deposit.SettledAt,
            Status = deposit.Status
        };
    }

    public static BankAccountDto MapAccount(BankAccount a) => new()
    {
        Id = a.Id,
        AccountNumber = a.AccountNumber,
        AccountType = a.AccountType,
        Balance = a.Balance,
        Currency = a.Currency,
        DailyTransferLimit = a.DailyTransferLimit,
        DailyWithdrawalLimit = a.DailyWithdrawalLimit,
        Status = a.Status,
        CreatedAt = a.CreatedAt,
        Cards = a.AtmCards.Select(c => new AtmCardSummaryDto
        {
            Id = c.Id,
            CardNumber = c.CardNumber,
            MaskedCardNumber = SecurityHelper.MaskCardNumber(c.CardNumber),
            Status = c.Status,
            FailedPinAttempts = c.FailedPinAttempts,
            IssuedAt = c.IssuedAt,
            ExpiresAt = c.ExpiresAt
        }).ToList()
    };
}
