using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

public class TransferService
{
    private readonly AppDbContext _db;
    private readonly AuthPolicyService _authPolicy;
    private readonly InterbankSwitchService _switchService;

    public TransferService(AppDbContext db, AuthPolicyService authPolicy, InterbankSwitchService switchService)
    {
        _db = db;
        _authPolicy = authPolicy;
        _switchService = switchService;
    }

    public InterbankLookupDto LookupInterbankAccount(string bankCode, string accountNumber) =>
        _switchService.LookupAccount(bankCode, accountNumber);

    public async Task<AuthMethodEvaluationResponse> EvaluateAuthMethodAsync(int userId, AuthMethodEvaluationRequest req)
    {
        var account = await _db.BankAccounts
            .FirstOrDefaultAsync(a => a.AccountNumber == req.FromAccountNumber.Trim() && a.UserId == userId)
            ?? throw new ApiException("Không tìm thấy tài khoản nguồn.", StatusCodes.Status404NotFound);

        return await _authPolicy.EvaluateAsync(
            userId,
            account.Id,
            req.Amount,
            req.DeviceId,
            req.DeviceName,
            req.Purpose,
            generateOtpIfOtpRequired: true);
    }

    public async Task<TransferDto> CreateTransferAsync(int userId, CreateTransferRequest req, string? ipAddress)
    {
        var fromNo = req.FromAccountNumber.Trim();
        var toNo = req.ToAccountNumber.Trim();
        var scope = string.Equals(req.TransferScope, "Interbank", StringComparison.OrdinalIgnoreCase) ? "Interbank" : "Internal";

        if (scope == "Internal" && fromNo == toNo)
            throw new ApiException("Không thể chuyển khoản đến chính tài khoản nguồn.");

        // 1. Chống gửi trùng trừ tiền 2 lần (IdempotencyKey)
        if (!string.IsNullOrWhiteSpace(req.IdempotencyKey))
        {
            var existing = await _db.Transfers
                .Include(t => t.FromAccount).ThenInclude(a => a.User)
                .Include(t => t.ToAccount!).ThenInclude(a => a.User)
                .FirstOrDefaultAsync(t => t.IdempotencyKey == req.IdempotencyKey.Trim() && t.Status == "Completed");

            if (existing is not null && existing.FromAccount.UserId == userId)
            {
                return MapTransfer(existing, existing.FromAccount.Balance, idempotentReplay: true);
            }
        }

        // 2. Nhánh mô phỏng hết giờ chờ phản hồi từ hệ thống ngân hàng lõi (Timeout)
        if (req.SimulateCoreTimeout)
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CORE_TIMEOUT",
                Detail = $"Hết giờ chờ phản hồi hệ thống lõi khi chuyển {req.Amount:N0} VND từ {fromNo} đến {toNo}",
                IpAddress = ipAddress
            });
            await _db.SaveChangesAsync();
            throw new ApiException("Hết thời gian chờ phản hồi từ Hệ thống Ngân hàng Lõi (Gateway Timeout 504). Giao dịch chưa được trừ tiền, vui lòng thử lại bằng cùng IdempotencyKey.", StatusCodes.Status504GatewayTimeout);
        }

        var fromAccountCheck = await _db.BankAccounts
            .FirstOrDefaultAsync(a => a.AccountNumber == fromNo && a.UserId == userId)
            ?? throw new ApiException("Không tìm thấy tài khoản nguồn.", StatusCodes.Status404NotFound);

        // 3. Áp dụng quy tắc xác thực theo Quyết định 2345/QĐ-NHNN + Strategy Pattern
        var policy = await _authPolicy.EvaluateAsync(
            userId, fromAccountCheck.Id, req.Amount, req.DeviceId, req.DeviceName, "Transfer", generateOtpIfOtpRequired: false);

        var authenticator = _authPolicy.ResolveStrategy(policy.RequiredMethod);
        await authenticator.VerifyAsync(new AuthVerificationContext
        {
            UserId = userId,
            OtpCode = req.OtpCode,
            BiometricVerified = req.BiometricVerified,
            BiometricToken = req.BiometricToken,
            Purpose = "Transfer",
            IpAddress = ipAddress
        });

        if (policy.RequiredMethod == "Biometric" && policy.IsNewDevice)
        {
            await _authPolicy.RegisterTrustedDeviceIfVerifiedAsync(userId, req.DeviceId, req.DeviceName);
        }

        await using var tx = await _db.Database.BeginTransactionAsync();

        var fromAccount = await _db.BankAccounts
            .Include(a => a.User)
            .FirstOrDefaultAsync(a => a.AccountNumber == fromNo)
            ?? throw new ApiException("Không tìm thấy tài khoản nguồn.", StatusCodes.Status404NotFound);

        if (fromAccount.Status != "Active" || fromAccount.User.Status != "Active")
            throw new ApiException("Tài khoản nguồn hiện không ở trạng thái hoạt động.");

        BankAccount? toAccount = null;
        string toOwnerName;
        decimal fee = 0m;
        string? switchTrace = null;

        if (scope == "Internal")
        {
            toAccount = await _db.BankAccounts
                .Include(a => a.User)
                .FirstOrDefaultAsync(a => a.AccountNumber == toNo)
                ?? throw new ApiException("Không tìm thấy tài khoản thụ hưởng nội bộ.", StatusCodes.Status404NotFound);

            if (toAccount.Status != "Active")
                throw new ApiException("Tài khoản thụ hưởng hiện đang bị khóa hoặc đóng.");

            toOwnerName = toAccount.User.FullName;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(req.ExternalBankCode))
                throw new ApiException("Vui lòng chọn ngân hàng nhận khi chuyển liên ngân hàng.");
            (switchTrace, fee, toOwnerName) = _switchService.RouteTransfer(
                req.ExternalBankCode, toNo, req.ExternalOwnerName, req.Amount);
        }

        var todayStart = DateTime.UtcNow.Date;
        var todayTransferred = (await _db.Transfers
            .Where(t => t.FromAccountId == fromAccount.Id && t.Status == "Completed" && t.CreatedAt >= todayStart)
            .Select(t => t.Amount)
            .ToListAsync()).Sum();

        if (todayTransferred + req.Amount > fromAccount.DailyTransferLimit)
            throw new ApiException($"Vượt hạn mức chuyển khoản trong ngày ({fromAccount.DailyTransferLimit:N0} VND). Đã chuyển hôm nay: {todayTransferred:N0} VND.");

        var totalDebit = req.Amount + fee;
        if (fromAccount.Balance < totalDebit)
            throw new ApiException("Số dư tài khoản không đủ (bao gồm phí nếu có).");

        fromAccount.Balance -= totalDebit;
        if (toAccount is not null)
        {
            toAccount.Balance += req.Amount;
        }

        var transferCode = SecurityHelper.GenerateCode(scope == "Interbank" ? "IBK" : "TRF");
        var note = string.IsNullOrWhiteSpace(req.Note) ? "Chuyển khoản trực tuyến" : req.Note.Trim();
        var idemKey = string.IsNullOrWhiteSpace(req.IdempotencyKey) ? Guid.NewGuid().ToString("N") : req.IdempotencyKey.Trim();

        var transfer = new Transfer
        {
            TransferCode = transferCode,
            IdempotencyKey = idemKey,
            FromAccountId = fromAccount.Id,
            ToAccountId = toAccount?.Id,
            ExternalBankCode = scope == "Interbank" ? req.ExternalBankCode?.Trim() : null,
            ExternalAccountNumber = scope == "Interbank" ? toNo : null,
            ExternalOwnerName = scope == "Interbank" ? toOwnerName : null,
            TransferScope = scope,
            Amount = req.Amount,
            Fee = fee,
            AuthMethod = policy.RequiredMethod,
            DeviceId = req.DeviceId,
            Note = note,
            Status = "Completed"
        };

        _db.Transfers.Add(transfer);

        _db.Transactions.Add(new Transaction
        {
            ReferenceCode = SecurityHelper.GenerateCode("OUT"),
            IdempotencyKey = idemKey,
            AccountId = fromAccount.Id,
            RelatedAccountNumber = scope == "Interbank" ? $"{req.ExternalBankCode}:{toNo}" : toNo,
            Type = scope == "Interbank" ? "InterbankOut" : "TransferOut",
            Amount = totalDebit,
            BalanceAfter = fromAccount.Balance,
            Channel = "Mobile",
            AuthMethod = policy.RequiredMethod,
            Description = scope == "Interbank"
                ? $"Chuyển liên ngân hàng ({req.ExternalBankCode} · NAPAS:{switchTrace}) đến {toNo} ({toOwnerName}) - {note}"
                : $"Chuyển khoản đến {toNo} ({toOwnerName}) - {note}",
            Status = "Success"
        });

        if (toAccount is not null)
        {
            _db.Transactions.Add(new Transaction
            {
                ReferenceCode = SecurityHelper.GenerateCode("INC"),
                AccountId = toAccount.Id,
                RelatedAccountNumber = fromAccount.AccountNumber,
                Type = "TransferIn",
                Amount = req.Amount,
                BalanceAfter = toAccount.Balance,
                Channel = "Mobile",
                AuthMethod = policy.RequiredMethod,
                Description = $"Nhận chuyển khoản từ {fromAccount.AccountNumber} ({fromAccount.User.FullName}) - {note}",
                Status = "Success"
            });
        }

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = scope == "Interbank" ? "INTERBANK_TRANSFER" : "ONLINE_TRANSFER",
            Detail = $"[{policy.RequiredMethod}] Chuyển {req.Amount:N0} VND từ {fromAccount.AccountNumber} đến {toNo} ({transferCode})",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return MapTransfer(transfer, fromAccount.Balance);
    }

    public async Task<List<TransferDto>> GetUserTransfersAsync(int userId)
    {
        var userAccountIds = await _db.BankAccounts
            .Where(a => a.UserId == userId)
            .Select(a => a.Id)
            .ToListAsync();

        var transfers = await _db.Transfers
            .Include(t => t.FromAccount).ThenInclude(a => a.User)
            .Include(t => t.ToAccount!).ThenInclude(a => a.User)
            .Where(t => userAccountIds.Contains(t.FromAccountId) || (t.ToAccountId != null && userAccountIds.Contains(t.ToAccountId.Value)))
            .OrderByDescending(t => t.CreatedAt)
            .Take(100)
            .ToListAsync();

        return transfers.Select(t => MapTransfer(t, 0)).ToList();
    }

    // Thanh toán hóa đơn (Điện, Nước, Internet, Học phí)
    public async Task<BillPaymentDto> PayBillAsync(int userId, CreateBillPaymentRequest req, string? ipAddress)
    {
        var providerMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["EVN"] = "Tập đoàn Điện lực Việt Nam (EVN)",
            ["WATER"] = "Cấp nước Đô thị (SAWACO/HAWACO)",
            ["TELECOM"] = "Viễn thông & Internet (VNPT/Viettel)",
            ["TUITION"] = "Cổng thanh toán Học phí Đại học"
        };

        if (!providerMap.TryGetValue(req.ProviderCode.Trim(), out var providerName))
            throw new ApiException("Nhà cung cấp hóa đơn không hợp lệ (EVN, WATER, TELECOM, TUITION).");

        var account = await _db.BankAccounts
            .FirstOrDefaultAsync(a => a.AccountNumber == req.FromAccountNumber.Trim() && a.UserId == userId)
            ?? throw new ApiException("Không tìm thấy tài khoản thanh toán.", StatusCodes.Status404NotFound);

        var idemKey = string.IsNullOrWhiteSpace(req.IdempotencyKey) ? Guid.NewGuid().ToString("N") : req.IdempotencyKey.Trim();
        var existingTx = await _db.Transactions
            .FirstOrDefaultAsync(t => t.AccountId == account.Id && t.IdempotencyKey == idemKey);
        if (existingTx is not null)
        {
            var existingBill = await _db.BillPayments.FirstOrDefaultAsync(b => b.ReferenceCode == existingTx.ReferenceCode);
            if (existingBill is not null)
            {
                return new BillPaymentDto
                {
                    Id = existingBill.Id,
                    BillCode = existingBill.BillCode,
                    AccountNumber = account.AccountNumber,
                    ProviderCode = existingBill.ProviderCode,
                    ProviderName = existingBill.ProviderName,
                    CustomerRef = existingBill.CustomerRef,
                    Amount = existingBill.Amount,
                    BalanceAfter = existingTx.BalanceAfter,
                    AuthMethod = existingBill.AuthMethod,
                    ReferenceCode = existingBill.ReferenceCode,
                    Status = existingBill.Status,
                    PaidAt = existingBill.PaidAt
                };
            }
        }

        var policy = await _authPolicy.EvaluateAsync(
            userId, account.Id, req.Amount, req.DeviceId, "Thiết bị thanh toán", "BillPayment", generateOtpIfOtpRequired: false);

        var authenticator = _authPolicy.ResolveStrategy(policy.RequiredMethod);
        await authenticator.VerifyAsync(new AuthVerificationContext
        {
            UserId = userId,
            OtpCode = req.OtpCode,
            BiometricVerified = req.BiometricVerified,
            BiometricToken = req.BiometricToken,
            Purpose = "BillPayment",
            IpAddress = ipAddress
        });

        if (policy.RequiredMethod == "Biometric" && policy.IsNewDevice)
        {
            await _authPolicy.RegisterTrustedDeviceIfVerifiedAsync(userId, req.DeviceId, "Thiết bị thanh toán");
        }

        await using var tx = await _db.Database.BeginTransactionAsync();

        if (account.Status != "Active")
            throw new ApiException("Tài khoản không ở trạng thái hoạt động.");

        var todayStart = DateTime.UtcNow.Date;
        var todayUsed = (await _db.Transactions
            .Where(t => t.AccountId == account.Id
                     && t.Status == "Success"
                     && t.CreatedAt >= todayStart
                     && (t.Type == "TransferOut" || t.Type == "InterbankOut" || t.Type == "BillPayment"))
            .Select(t => t.Amount)
            .ToListAsync()).Sum();

        if (todayUsed + req.Amount > account.DailyTransferLimit)
            throw new ApiException($"Vượt hạn mức giao dịch trong ngày ({account.DailyTransferLimit:N0} VND).");

        if (account.Balance < req.Amount)
            throw new ApiException("Số dư tài khoản không đủ để thanh toán hóa đơn.");

        account.Balance -= req.Amount;
        var billCode = SecurityHelper.GenerateCode("BILL");
        var refCode = SecurityHelper.GenerateCode("PAY");

        var bill = new BillPayment
        {
            BillCode = billCode,
            AccountId = account.Id,
            ProviderCode = req.ProviderCode.Trim().ToUpperInvariant(),
            ProviderName = providerName,
            CustomerRef = req.CustomerRef.Trim(),
            Amount = req.Amount,
            AuthMethod = policy.RequiredMethod,
            ReferenceCode = refCode,
            Status = "Paid"
        };

        _db.BillPayments.Add(bill);
        _db.Transactions.Add(new Transaction
        {
            ReferenceCode = refCode,
            IdempotencyKey = idemKey,
            AccountId = account.Id,
            RelatedAccountNumber = req.CustomerRef.Trim(),
            Type = "BillPayment",
            Amount = req.Amount,
            BalanceAfter = account.Balance,
            Channel = "Mobile",
            AuthMethod = policy.RequiredMethod,
            Description = $"Thanh toán hóa đơn {bill.ProviderCode} - Mã KH {bill.CustomerRef}",
            Status = "Success"
        });

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "BILL_PAYMENT",
            Detail = $"[{policy.RequiredMethod}] Thanh toán {req.Amount:N0} VND cho {bill.ProviderCode} ({bill.CustomerRef})",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return new BillPaymentDto
        {
            Id = bill.Id,
            BillCode = bill.BillCode,
            AccountNumber = account.AccountNumber,
            ProviderCode = bill.ProviderCode,
            ProviderName = bill.ProviderName,
            CustomerRef = bill.CustomerRef,
            Amount = bill.Amount,
            BalanceAfter = account.Balance,
            AuthMethod = bill.AuthMethod,
            ReferenceCode = bill.ReferenceCode,
            Status = bill.Status,
            PaidAt = bill.PaidAt
        };
    }

    public async Task<List<BillPaymentDto>> GetUserBillPaymentsAsync(int userId)
    {
        return await _db.BillPayments
            .Include(b => b.Account)
            .Where(b => b.Account.UserId == userId)
            .OrderByDescending(b => b.PaidAt)
            .Take(50)
            .Select(b => new BillPaymentDto
            {
                Id = b.Id,
                BillCode = b.BillCode,
                AccountNumber = b.Account.AccountNumber,
                ProviderCode = b.ProviderCode,
                ProviderName = b.ProviderName,
                CustomerRef = b.CustomerRef,
                Amount = b.Amount,
                BalanceAfter = 0,
                AuthMethod = b.AuthMethod,
                ReferenceCode = b.ReferenceCode,
                Status = b.Status,
                PaidAt = b.PaidAt
            })
            .ToListAsync();
    }

    private static TransferDto MapTransfer(Transfer t, decimal balanceAfter, bool idempotentReplay = false) => new()
    {
        Id = t.Id,
        TransferCode = t.TransferCode,
        IdempotencyKey = t.IdempotencyKey,
        TransferScope = t.TransferScope,
        FromAccountNumber = t.FromAccount.AccountNumber,
        FromOwnerName = t.FromAccount.User.FullName,
        ToAccountNumber = t.ToAccount?.AccountNumber ?? t.ExternalAccountNumber ?? string.Empty,
        ToOwnerName = t.ToAccount?.User.FullName ?? t.ExternalOwnerName ?? string.Empty,
        ExternalBankCode = t.ExternalBankCode,
        Amount = t.Amount,
        Fee = t.Fee,
        BalanceAfter = balanceAfter,
        AuthMethod = t.AuthMethod,
        Note = t.Note,
        Status = t.Status,
        IdempotentReplay = idempotentReplay,
        CreatedAt = t.CreatedAt
    };
}
