using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

// ============================================================================
// Mẫu thiết kế TEMPLATE METHOD (Chương 5 - Đồ án 9): AtmTransactionTemplate
// Chu trình chuẩn: CardReader+Keypad+PinAuthenticator -> Kiểm tra ATM/Session
// -> Kiểm tra nghiệp vụ -> Ngân hàng lõi -> CashDispenser -> ReceiptPrinter / Đảo GD
// ============================================================================
public abstract class AtmTransactionTemplate
{
    protected readonly AppDbContext Db;
    protected readonly IAuthenticator PinAuth;
    protected readonly AtmTerminal Terminal;

    protected AtmTransactionTemplate(AppDbContext db)
    {
        Db = db;
        PinAuth = new PinAuthenticator(db);
        Terminal = new AtmTerminal();
    }

    public async Task<AtmTransactionReceiptDto> ExecuteAsync(
        int machineId,
        string rawCardNumber,
        string rawPin,
        string? sessionCode,
        string? ipAddress)
    {
        var cardNumber = Terminal.CardReader.ReadCard(rawCardNumber);
        var pin = Terminal.Keypad.ReadPin(rawPin);

        var card = await Db.AtmCards
            .Include(c => c.Account).ThenInclude(a => a.User)
            .FirstOrDefaultAsync(c => c.CardNumber == cardNumber)
            ?? throw new ApiException("Không tìm thấy số thẻ ATM.", StatusCodes.Status404NotFound);

        if (card.Account.Status != "Active" || card.Account.User.Status != "Active")
            throw new ApiException("Tài khoản ngân hàng liên kết đang bị khóa hoặc đóng băng.", StatusCodes.Status403Forbidden);

        var machine = await Db.AtmMachines
            .Include(m => m.CashDenominations)
            .FirstOrDefaultAsync(m => m.Id == machineId)
            ?? throw new ApiException("Không tìm thấy máy ATM.", StatusCodes.Status404NotFound);

        AtmSession? session = null;
        if (!string.IsNullOrWhiteSpace(sessionCode))
        {
            session = await Db.AtmSessions.FirstOrDefaultAsync(s => s.SessionCode == sessionCode.Trim());
            if (session is not null)
            {
                if (session.State is "Closed" or "TimedOut" or "CardRetained")
                    throw new ApiException($"Phiên ATM {session.SessionCode} đã kết thúc ({session.State}). Vui lòng đưa thẻ vào lại.");

                if (session.ExpiresAt <= DateTime.UtcNow)
                {
                    await CloseSessionInternalAsync(session, machine, "TimedOut", "Hết thời gian chờ thao tác trên máy ATM.");
                    throw new ApiException("Phiên giao dịch ATM đã hết thời gian chờ (Timeout). Máy đã tự động trả thẻ.", StatusCodes.Status408RequestTimeout);
                }
            }
        }

        // Bước 1: Xác thực PIN qua Strategy PinAuthenticator (sai 3 lần -> Retained / Giữ thẻ)
        try
        {
            await PinAuth.VerifyAsync(new AuthVerificationContext
            {
                UserId = card.Account.UserId,
                Card = card,
                Pin = pin,
                IpAddress = ipAddress
            });
        }
        catch (ApiException)
        {
            if (card.Status == "Retained" && session is not null)
            {
                await CloseSessionInternalAsync(session, machine, "CardRetained", "Nhập sai PIN quá 3 lần - Máy giữ thẻ.");
            }
            throw;
        }

        // Bước 2: Kiểm tra trạng thái máy ATM (Off | Online | Serving | OutOfCash | Maintenance)
        if (machine.Status == "Off" || machine.Status == "Maintenance")
            throw new ApiException($"Máy ATM {machine.MachineCode} hiện đang {machine.Status}, không thể phục vụ.");

        if (session is not null)
        {
            session.State = "Processing";
            session.LastActivityAt = DateTime.UtcNow;
            session.ExpiresAt = DateTime.UtcNow.AddSeconds(AtmService.SessionTimeoutSeconds);
            await Db.SaveChangesAsync();
        }

        // Bước 3 & 4 & 5: Thực thi nghiệp vụ cụ thể + Đảo giao dịch nếu lỗi phần cứng
        var receipt = await ProcessCoreAndHardwareAsync(card, machine, session, ipAddress);

        if (session is not null)
        {
            session.State = "SelectingTransaction";
            session.LastActivityAt = DateTime.UtcNow;
            session.ExpiresAt = DateTime.UtcNow.AddSeconds(AtmService.SessionTimeoutSeconds);
            if (machine.Status == "Online") machine.Status = "Serving";
            await Db.SaveChangesAsync();
            receipt.SessionCode = session.SessionCode;
            receipt.SessionState = session.State;
        }

        receipt.MachineStatus = machine.Status;
        return receipt;
    }

    protected static async Task CloseSessionInternalAsync(AtmSession session, AtmMachine machine, string state, string reason)
    {
        session.State = state;
        session.EndedAt = DateTime.UtcNow;
        session.CloseReason = reason;
        if (machine.Status == "Serving")
        {
            machine.Status = machine.CashAvailable < 50_000m ? "OutOfCash" : "Online";
            machine.UpdatedAt = DateTime.UtcNow;
        }
        await Task.CompletedTask;
    }

    protected abstract Task<AtmTransactionReceiptDto> ProcessCoreAndHardwareAsync(
        AtmCard card,
        AtmMachine machine,
        AtmSession? session,
        string? ipAddress);
}

public class AtmWithdrawalOperation : AtmTransactionTemplate
{
    private readonly decimal _amount;
    private readonly string? _idempotencyKey;
    private readonly bool _simulateDispenserJam;

    public AtmWithdrawalOperation(AppDbContext db, decimal amount, string? idempotencyKey, bool simulateDispenserJam)
        : base(db)
    {
        _amount = amount;
        _idempotencyKey = idempotencyKey;
        _simulateDispenserJam = simulateDispenserJam;
    }

    protected override async Task<AtmTransactionReceiptDto> ProcessCoreAndHardwareAsync(
        AtmCard card, AtmMachine machine, AtmSession? session, string? ipAddress)
    {
        // Chống trừ tiền 2 lần theo IdempotencyKey (kiểm tra trước cả khi kiểm tra số dư để replay chính xác)
        var idemKey = string.IsNullOrWhiteSpace(_idempotencyKey) ? Guid.NewGuid().ToString("N") : _idempotencyKey.Trim();
        var existing = await Db.Transactions.FirstOrDefaultAsync(t => t.AccountId == card.AccountId && t.IdempotencyKey == idemKey);
        if (existing is not null)
        {
            if (existing.Status == "Reversed")
            {
                var relatedRev = await Db.Transactions
                    .Where(t => t.AccountId == card.AccountId && t.Type == "Reversal" && t.Description.Contains(existing.ReferenceCode))
                    .OrderByDescending(t => t.Id)
                    .FirstOrDefaultAsync();

                return Terminal.ReceiptPrinter.Print(
                    existing.ReferenceCode,
                    machine,
                    card,
                    "Reversal",
                    existing.Amount,
                    relatedRev?.BalanceAfter ?? card.Account.Balance,
                    $"Giao dịch trùng mã IdempotencyKey ({idemKey}) đã được đảo hoàn tiền trước đó — không trừ tiền lần 2.",
                    reversalReferenceCode: relatedRev?.ReferenceCode ?? "REVERSED",
                    idempotentReplay: true);
            }

            return Terminal.ReceiptPrinter.Print(
                existing.ReferenceCode,
                machine,
                card,
                existing.Type,
                existing.Amount,
                existing.BalanceAfter,
                $"Giao dịch trùng mã IdempotencyKey ({idemKey}) đã được xử lý trước đó — không trừ tiền lần 2.",
                idempotentReplay: true);
        }

        if (_amount % 50_000m != 0)
            throw new ApiException("Số tiền rút tại ATM phải là bội số của 50.000 VND.");

        if (machine.Status != "Online" && machine.Status != "Serving")
            throw new ApiException($"Máy ATM {machine.MachineCode} hiện đang {machine.Status}, không thể rút tiền.");

        if (machine.CashAvailable < _amount)
            throw new ApiException($"Máy ATM {machine.MachineCode} không đủ tiền mặt (còn {machine.CashAvailable:N0} VND).");

        var todayStart = DateTime.UtcNow.Date;
        var todayWithdrawn = (await Db.Transactions
            .Where(t => t.AccountId == card.AccountId && t.Type == "AtmWithdraw" && t.Status == "Success" && t.CreatedAt >= todayStart)
            .Select(t => t.Amount)
            .ToListAsync()).Sum();

        if (todayWithdrawn + _amount > card.Account.DailyWithdrawalLimit)
            throw new ApiException($"Vượt hạn mức rút tiền ATM trong ngày ({card.Account.DailyWithdrawalLimit:N0} VND). Đã rút hôm nay: {todayWithdrawn:N0} VND.");

        if (card.Account.Balance < _amount)
            throw new ApiException("Số dư tài khoản không đủ để thực hiện giao dịch.");

        // Tính phân bổ tờ tiền theo khay mệnh giá (500k -> 200k -> 100k -> 50k) qua CashDispenser
        var dispensed = Terminal.CashDispenser.ComputeDispensePlan(machine.CashDenominations.ToList(), (long)_amount);

        await using var tx = await Db.Database.BeginTransactionAsync();

        // Bước 4: Ghi nợ tại Ngân hàng lõi
        card.Account.Balance -= _amount;
        var debitRef = SecurityHelper.GenerateCode("ATM");

        // Bước 5: Kích hoạt phần cứng CashDispenser nhả tiền
        try
        {
            Terminal.CashDispenser.Dispense(dispensed, _simulateDispenserJam);
        }
        catch (DispenserJamException)
        {
            // Nhánh BREAK trong sơ đồ tuần tự: máy không nhả được tiền -> gửi lệnh ĐẢO GIAO DỊCH (Reversal) về Core Banking
            var balanceDuringDebit = card.Account.Balance;
            card.Account.Balance += _amount; // Hoàn lại tiền cho khách

            var reversalRef = SecurityHelper.GenerateCode("REV");
            Db.Transactions.AddRange(
                new Transaction
                {
                    ReferenceCode = debitRef,
                    IdempotencyKey = idemKey,
                    AccountId = card.AccountId,
                    AtmMachineId = machine.Id,
                    Type = "AtmWithdraw",
                    Amount = _amount,
                    BalanceAfter = balanceDuringDebit,
                    Channel = "ATM",
                    AuthMethod = "PIN",
                    Description = $"[LỖI KHAY NHẢ TIỀN] Rút tiền tại {machine.MachineCode} thất bại",
                    Status = "Reversed"
                },
                new Transaction
                {
                    ReferenceCode = reversalRef,
                    AccountId = card.AccountId,
                    AtmMachineId = machine.Id,
                    Type = "Reversal",
                    Amount = _amount,
                    BalanceAfter = card.Account.Balance,
                    Channel = "ATM",
                    AuthMethod = "System",
                    Description = $"Đảo giao dịch {debitRef} do máy ATM {machine.MachineCode} kẹt khay nhả tiền",
                    Status = "Success"
                }
            );

            Db.AuditLogs.Add(new AuditLog
            {
                UserId = card.Account.UserId,
                Action = "ATM_DISPENSER_REVERSAL",
                Detail = $"Lỗi nhả tiền tại {machine.MachineCode} -> Tự động đảo {debitRef} (Mã đảo: {reversalRef}), hoàn {_amount:N0} VND",
                IpAddress = ipAddress
            });

            await Db.SaveChangesAsync();
            await tx.CommitAsync();

            return Terminal.ReceiptPrinter.Print(
                debitRef,
                machine,
                card,
                "Reversal",
                _amount,
                card.Account.Balance,
                $"Khay nhả tiền ATM gặp sự cố! Hệ thống đã tự động gửi LỆNH ĐẢO GIAO DỊCH ({reversalRef}) hoàn lại {_amount:N0} VND.",
                reversalReferenceCode: reversalRef);
        }

        // Trừ quỹ tiền mặt & từng khay mệnh giá của máy ATM
        foreach (var note in dispensed)
        {
            var cassette = machine.CashDenominations.First(c => c.Denomination == note.Denomination);
            cassette.Quantity -= note.Quantity;
            cassette.UpdatedAt = DateTime.UtcNow;
        }

        machine.CashAvailable -= _amount;
        machine.UpdatedAt = DateTime.UtcNow;
        if (machine.CashAvailable < 50_000m) machine.Status = "OutOfCash";

        Db.Transactions.Add(new Transaction
        {
            ReferenceCode = debitRef,
            IdempotencyKey = idemKey,
            AccountId = card.AccountId,
            AtmMachineId = machine.Id,
            Type = "AtmWithdraw",
            Amount = _amount,
            BalanceAfter = card.Account.Balance,
            Channel = "ATM",
            AuthMethod = "PIN",
            Description = $"Rút tiền mặt tại {machine.MachineCode} ({machine.Location})",
            Status = "Success"
        });

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = card.Account.UserId,
            Action = "ATM_WITHDRAW",
            Detail = $"Rút {_amount:N0} VND tại {machine.MachineCode} - Thẻ {SecurityHelper.MaskCardNumber(card.CardNumber)}",
            IpAddress = ipAddress
        });

        await Db.SaveChangesAsync();
        await tx.CommitAsync();

        return Terminal.ReceiptPrinter.Print(
            debitRef,
            machine,
            card,
            "AtmWithdraw",
            _amount,
            card.Account.Balance,
            "Rút tiền thành công. Vui lòng nhận tiền, biên lai và thẻ tại khe máy ATM.",
            dispensedNotes: dispensed);
    }
}

public class AtmDepositOperation : AtmTransactionTemplate
{
    private readonly decimal _amount;
    private readonly string? _idempotencyKey;

    public AtmDepositOperation(AppDbContext db, decimal amount, string? idempotencyKey = null) : base(db)
    {
        _amount = amount;
        _idempotencyKey = idempotencyKey;
    }

    protected override async Task<AtmTransactionReceiptDto> ProcessCoreAndHardwareAsync(
        AtmCard card, AtmMachine machine, AtmSession? session, string? ipAddress)
    {
        var idemKey = string.IsNullOrWhiteSpace(_idempotencyKey) ? Guid.NewGuid().ToString("N") : _idempotencyKey.Trim();
        var existing = await Db.Transactions.FirstOrDefaultAsync(t => t.AccountId == card.AccountId && t.IdempotencyKey == idemKey);
        if (existing is not null)
        {
            return Terminal.ReceiptPrinter.Print(
                existing.ReferenceCode,
                machine,
                card,
                existing.Type,
                existing.Amount,
                existing.BalanceAfter,
                "Giao dịch nộp tiền đã được xử lý trước đó (Idempotent).",
                idempotentReplay: true);
        }

        if (_amount % 50_000m != 0)
            throw new ApiException("Số tiền nộp tại ATM phải là bội số của 50.000 VND.");

        await using var tx = await Db.Database.BeginTransactionAsync();

        card.Account.Balance += _amount;
        machine.CashAvailable += _amount;

        // Phân bổ tiền nộp vào khay (ưu tiên 500k -> 200k -> 100k -> 50k)
        var rem = (long)_amount;
        foreach (var denom in new[] { 500_000, 200_000, 100_000, 50_000 })
        {
            var count = (int)(rem / denom);
            if (count <= 0) continue;
            var cassette = machine.CashDenominations.FirstOrDefault(c => c.Denomination == denom);
            if (cassette is null)
            {
                cassette = new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = denom, Quantity = 0 };
                Db.AtmCashDenominations.Add(cassette);
            }
            cassette.Quantity += count;
            cassette.UpdatedAt = DateTime.UtcNow;
            rem -= (long)count * denom;
        }

        if (machine.Status == "OutOfCash" && machine.CashAvailable >= 50_000m)
            machine.Status = session is not null ? "Serving" : "Online";
        machine.UpdatedAt = DateTime.UtcNow;

        var refCode = SecurityHelper.GenerateCode("CDM");
        Db.Transactions.Add(new Transaction
        {
            ReferenceCode = refCode,
            IdempotencyKey = idemKey,
            AccountId = card.AccountId,
            AtmMachineId = machine.Id,
            Type = "AtmDeposit",
            Amount = _amount,
            BalanceAfter = card.Account.Balance,
            Channel = "ATM",
            AuthMethod = "PIN",
            Description = $"Nộp tiền mặt tại {machine.MachineCode} ({machine.Location})",
            Status = "Success"
        });

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = card.Account.UserId,
            Action = "ATM_DEPOSIT",
            Detail = $"Nộp {_amount:N0} VND tại {machine.MachineCode} - Thẻ {SecurityHelper.MaskCardNumber(card.CardNumber)}",
            IpAddress = ipAddress
        });

        await Db.SaveChangesAsync();
        await tx.CommitAsync();

        return Terminal.ReceiptPrinter.Print(
            refCode,
            machine,
            card,
            "AtmDeposit",
            _amount,
            card.Account.Balance,
            "Nộp tiền vào tài khoản thành công.");
    }
}

public class AtmTransferOperation : AtmTransactionTemplate
{
    private readonly InterbankSwitchService _switchService;
    private readonly string _toAccountNumber;
    private readonly string _scope;
    private readonly string? _externalBankCode;
    private readonly string? _externalOwnerName;
    private readonly decimal _amount;
    private readonly string _note;
    private readonly string? _idempotencyKey;

    public AtmTransferOperation(
        AppDbContext db,
        InterbankSwitchService switchService,
        string toAccountNumber,
        string scope,
        string? externalBankCode,
        string? externalOwnerName,
        decimal amount,
        string note,
        string? idempotencyKey = null) : base(db)
    {
        _switchService = switchService;
        _toAccountNumber = toAccountNumber.Trim();
        _scope = string.Equals(scope, "Interbank", StringComparison.OrdinalIgnoreCase) ? "Interbank" : "Internal";
        _externalBankCode = externalBankCode;
        _externalOwnerName = externalOwnerName;
        _amount = amount;
        _note = string.IsNullOrWhiteSpace(note) ? "Chuyển khoản tại ATM" : note.Trim();
        _idempotencyKey = idempotencyKey;
    }

    protected override async Task<AtmTransactionReceiptDto> ProcessCoreAndHardwareAsync(
        AtmCard card, AtmMachine machine, AtmSession? session, string? ipAddress)
    {
        var idemKey = string.IsNullOrWhiteSpace(_idempotencyKey) ? Guid.NewGuid().ToString("N") : _idempotencyKey.Trim();
        var existing = await Db.Transactions.FirstOrDefaultAsync(t => t.AccountId == card.AccountId && t.IdempotencyKey == idemKey);
        if (existing is not null)
        {
            return Terminal.ReceiptPrinter.Print(
                existing.ReferenceCode,
                machine,
                card,
                existing.Type,
                existing.Amount,
                existing.BalanceAfter,
                "Giao dịch chuyển khoản tại ATM đã được xử lý trước đó (Idempotent).",
                relatedAccountNumber: existing.RelatedAccountNumber,
                idempotentReplay: true);
        }

        if (_scope == "Internal" && card.Account.AccountNumber == _toAccountNumber)
            throw new ApiException("Không thể chuyển khoản đến chính tài khoản nguồn.");

        BankAccount? toAccount = null;
        string toOwnerName;
        decimal fee = 0m;
        string? switchTrace = null;

        if (_scope == "Internal")
        {
            toAccount = await Db.BankAccounts
                .Include(a => a.User)
                .FirstOrDefaultAsync(a => a.AccountNumber == _toAccountNumber)
                ?? throw new ApiException("Không tìm thấy tài khoản thụ hưởng.", StatusCodes.Status404NotFound);

            if (toAccount.Status != "Active")
                throw new ApiException("Tài khoản thụ hưởng hiện đang bị khóa hoặc đóng.");

            toOwnerName = toAccount.User.FullName;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(_externalBankCode))
                throw new ApiException("Vui lòng chọn ngân hàng nhận khi chuyển liên ngân hàng tại ATM.");
            (switchTrace, fee, toOwnerName) = _switchService.RouteTransfer(_externalBankCode, _toAccountNumber, _externalOwnerName, _amount);
        }

        var totalDebit = _amount + fee;
        if (card.Account.Balance < totalDebit)
            throw new ApiException("Số dư tài khoản không đủ để thực hiện chuyển khoản tại ATM.");

        await using var tx = await Db.Database.BeginTransactionAsync();

        card.Account.Balance -= totalDebit;
        if (toAccount is not null)
        {
            toAccount.Balance += _amount;
        }

        var refCode = SecurityHelper.GenerateCode("ATR");
        var transferCode = SecurityHelper.GenerateCode(_scope == "Interbank" ? "IBK" : "TRF");

        Db.Transfers.Add(new Transfer
        {
            TransferCode = transferCode,
            IdempotencyKey = idemKey,
            FromAccountId = card.AccountId,
            ToAccountId = toAccount?.Id,
            ExternalBankCode = _scope == "Interbank" ? _externalBankCode?.Trim() : null,
            ExternalAccountNumber = _scope == "Interbank" ? _toAccountNumber : null,
            ExternalOwnerName = _scope == "Interbank" ? toOwnerName : null,
            TransferScope = _scope,
            Amount = _amount,
            Fee = fee,
            AuthMethod = "PIN",
            Note = _note,
            Status = "Completed"
        });

        Db.Transactions.Add(new Transaction
        {
            ReferenceCode = refCode,
            IdempotencyKey = idemKey,
            AccountId = card.AccountId,
            RelatedAccountNumber = _scope == "Interbank" ? $"{_externalBankCode}:{_toAccountNumber}" : _toAccountNumber,
            AtmMachineId = machine.Id,
            Type = _scope == "Interbank" ? "InterbankOut" : "AtmTransferOut",
            Amount = totalDebit,
            BalanceAfter = card.Account.Balance,
            Channel = "ATM",
            AuthMethod = "PIN",
            Description = _scope == "Interbank"
                ? $"Chuyển liên ngân hàng tại {machine.MachineCode} ({_externalBankCode}, NAPAS:{switchTrace}) đến {_toAccountNumber} ({toOwnerName}) - {_note}"
                : $"Chuyển khoản tại {machine.MachineCode} đến {_toAccountNumber} ({toOwnerName}) - {_note}",
            Status = "Success"
        });

        if (toAccount is not null)
        {
            Db.Transactions.Add(new Transaction
            {
                ReferenceCode = SecurityHelper.GenerateCode("INC"),
                AccountId = toAccount.Id,
                RelatedAccountNumber = card.Account.AccountNumber,
                AtmMachineId = machine.Id,
                Type = "TransferIn",
                Amount = _amount,
                BalanceAfter = toAccount.Balance,
                Channel = "ATM",
                AuthMethod = "PIN",
                Description = $"Nhận chuyển khoản từ ATM {machine.MachineCode} ({card.Account.AccountNumber}) - {_note}",
                Status = "Success"
            });
        }

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = card.Account.UserId,
            Action = _scope == "Interbank" ? "ATM_INTERBANK_TRANSFER" : "ATM_TRANSFER",
            Detail = $"Chuyển {_amount:N0} VND tại {machine.MachineCode} từ {card.Account.AccountNumber} đến {_toAccountNumber}",
            IpAddress = ipAddress
        });

        await Db.SaveChangesAsync();
        await tx.CommitAsync();

        return Terminal.ReceiptPrinter.Print(
            refCode,
            machine,
            card,
            _scope == "Interbank" ? "InterbankOut" : "AtmTransferOut",
            _amount,
            card.Account.Balance,
            _scope == "Interbank"
                ? $"Chuyển khoản liên ngân hàng ({_externalBankCode} - {switchTrace}) đến {_toAccountNumber} ({toOwnerName}) thành công."
                : $"Chuyển khoản tại ATM đến {_toAccountNumber} ({toOwnerName}) thành công.",
            relatedAccountNumber: _scope == "Interbank" ? $"{_externalBankCode}:{_toAccountNumber}" : _toAccountNumber);
    }
}

public class AtmInquiryOperation : AtmTransactionTemplate
{
    public AtmInquiryOperation(AppDbContext db) : base(db) { }

    protected override async Task<AtmTransactionReceiptDto> ProcessCoreAndHardwareAsync(
        AtmCard card, AtmMachine machine, AtmSession? session, string? ipAddress)
    {
        var refCode = SecurityHelper.GenerateCode("INQ");
        Db.Transactions.Add(new Transaction
        {
            ReferenceCode = refCode,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            AccountId = card.AccountId,
            AtmMachineId = machine.Id,
            Type = "AtmInquiry",
            Amount = 0m,
            BalanceAfter = card.Account.Balance,
            Channel = "ATM",
            AuthMethod = "PIN",
            Description = $"Vấn tin số dư tại {machine.MachineCode}",
            Status = "Success"
        });
        await Db.SaveChangesAsync();

        return Terminal.ReceiptPrinter.Print(
            refCode,
            machine,
            card,
            "AtmInquiry",
            0m,
            card.Account.Balance,
            $"Số dư hiện tại của quý khách là {card.Account.Balance:N0} VND.");
    }
}

public class AtmService
{
    public const int SessionTimeoutSeconds = 120;
    private readonly AppDbContext _db;
    private readonly InterbankSwitchService _switchService;

    public AtmService(AppDbContext db, InterbankSwitchService switchService)
    {
        _db = db;
        _switchService = switchService;
    }

    public async Task ExpireStaleSessionsAsync()
    {
        var now = DateTime.UtcNow;
        var stale = await _db.AtmSessions
            .Include(s => s.AtmMachine)
            .Where(s => (s.State == "WaitingPin" || s.State == "SelectingTransaction" || s.State == "Processing")
                     && s.ExpiresAt <= now)
            .ToListAsync();

        if (stale.Count == 0) return;

        foreach (var s in stale)
        {
            s.State = "TimedOut";
            s.EndedAt = now;
            s.CloseReason = "Hết giờ chờ thao tác trên máy ATM - tự động trả thẻ.";
            if (s.AtmMachine.Status == "Serving")
            {
                s.AtmMachine.Status = s.AtmMachine.CashAvailable < 50_000m ? "OutOfCash" : "Online";
                s.AtmMachine.UpdatedAt = now;
            }
        }
        await _db.SaveChangesAsync();
    }

    public async Task<List<AtmMachineDto>> GetMachinesAsync()
    {
        await ExpireStaleSessionsAsync();

        var machines = await _db.AtmMachines
            .Include(m => m.CashDenominations)
            .OrderBy(m => m.Id)
            .ToListAsync();

        return machines.Select(m => new AtmMachineDto
        {
            Id = m.Id,
            MachineCode = m.MachineCode,
            Location = m.Location,
            CashAvailable = m.CashAvailable,
            Status = m.Status,
            UpdatedAt = m.UpdatedAt,
            Denominations = m.CashDenominations
                .OrderByDescending(d => d.Denomination)
                .Select(d => new CashDenominationDto { Denomination = d.Denomination, Quantity = d.Quantity })
                .ToList()
        }).ToList();
    }

    public async Task<List<AtmCardSummaryDto>> GetUserCardsAsync(int userId)
    {
        var cards = await _db.AtmCards
            .Include(c => c.Account)
            .Where(c => c.Account.UserId == userId)
            .OrderBy(c => c.Id)
            .ToListAsync();

        return cards.Select(c => new AtmCardSummaryDto
        {
            Id = c.Id,
            CardNumber = c.CardNumber,
            MaskedCardNumber = SecurityHelper.MaskCardNumber(c.CardNumber),
            Status = c.Status,
            FailedPinAttempts = c.FailedPinAttempts,
            IssuedAt = c.IssuedAt,
            ExpiresAt = c.ExpiresAt
        }).ToList();
    }

    public async Task<AtmSessionDto> InsertCardAsync(AtmInsertCardRequest req, string? ipAddress)
    {
        await ExpireStaleSessionsAsync();

        var terminal = new AtmTerminal();
        var cardNumber = terminal.CardReader.ReadCard(req.CardNumber);

        var machine = await _db.AtmMachines.FirstOrDefaultAsync(m => m.Id == req.MachineId)
            ?? throw new ApiException("Không tìm thấy máy ATM.", StatusCodes.Status404NotFound);

        if (machine.Status is "Off" or "Maintenance")
            throw new ApiException($"Máy ATM {machine.MachineCode} hiện đang ở trạng thái {machine.Status}, không thể nhận thẻ.");

        var card = await _db.AtmCards
            .Include(c => c.Account).ThenInclude(a => a.User)
            .FirstOrDefaultAsync(c => c.CardNumber == cardNumber)
            ?? throw new ApiException("Không tìm thấy số thẻ ATM.", StatusCodes.Status404NotFound);

        if (card.Status == "Retained")
            throw new ApiException("Thẻ đã bị giữ (Retained) trước đó. Vui lòng liên hệ nhân viên ngân hàng.", StatusCodes.Status403Forbidden);

        if (card.Status == "Locked")
            throw new ApiException("Thẻ ATM đang bị khóa. Vui lòng liên hệ ngân hàng.", StatusCodes.Status403Forbidden);

        if (card.ExpiresAt <= DateTime.UtcNow)
            throw new ApiException("Thẻ ATM đã hết hạn sử dụng.", StatusCodes.Status403Forbidden);

        // Đóng các phiên cũ còn treo trên máy này (nếu có)
        var oldSessions = await _db.AtmSessions
            .Where(s => s.AtmMachineId == machine.Id && (s.State == "WaitingPin" || s.State == "SelectingTransaction"))
            .ToListAsync();
        foreach (var old in oldSessions)
        {
            old.State = "Closed";
            old.EndedAt = DateTime.UtcNow;
            old.CloseReason = "Phiên mới được khởi tạo.";
        }

        if (machine.Status == "Online")
        {
            machine.Status = "Serving";
            machine.UpdatedAt = DateTime.UtcNow;
        }

        var now = DateTime.UtcNow;
        var session = new AtmSession
        {
            SessionCode = SecurityHelper.GenerateCode("SES"),
            AtmMachineId = machine.Id,
            AtmCardId = card.Id,
            State = "WaitingPin",
            StartedAt = now,
            LastActivityAt = now,
            ExpiresAt = now.AddSeconds(SessionTimeoutSeconds)
        };
        _db.AtmSessions.Add(session);

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = card.Account.UserId,
            Action = "ATM_CARD_INSERTED",
            Detail = $"Đưa thẻ {SecurityHelper.MaskCardNumber(card.CardNumber)} vào máy {machine.MachineCode} (Phiên {session.SessionCode})",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();

        return new AtmSessionDto
        {
            SessionCode = session.SessionCode,
            AtmMachineId = machine.Id,
            MachineCode = machine.MachineCode,
            MachineStatus = machine.Status,
            SessionState = session.State,
            MaskedCardNumber = SecurityHelper.MaskCardNumber(card.CardNumber),
            ExpiresAt = session.ExpiresAt,
            TimeoutSecondsRemaining = SessionTimeoutSeconds,
            Message = "Đầu đọc thẻ (CardReader) đã nhận thẻ. Xin mời nhập mã PIN."
        };
    }

    public async Task<AtmVerifyCardResponse> VerifyCardAsync(AtmVerifyCardRequest req, string? ipAddress)
    {
        await ExpireStaleSessionsAsync();

        var terminal = new AtmTerminal();
        var cardNumber = terminal.CardReader.ReadCard(req.CardNumber);
        var pin = terminal.Keypad.ReadPin(req.Pin);

        var card = await _db.AtmCards
            .Include(c => c.Account).ThenInclude(a => a.User)
            .FirstOrDefaultAsync(c => c.CardNumber == cardNumber)
            ?? throw new ApiException("Không tìm thấy số thẻ ATM.", StatusCodes.Status404NotFound);

        if (card.Account.Status != "Active" || card.Account.User.Status != "Active")
            throw new ApiException("Tài khoản ngân hàng liên kết đang bị khóa hoặc đóng băng.", StatusCodes.Status403Forbidden);

        AtmMachine? machine = null;
        if (req.MachineId.HasValue)
        {
            machine = await _db.AtmMachines.FirstOrDefaultAsync(m => m.Id == req.MachineId.Value);
        }

        AtmSession? session = null;
        if (!string.IsNullOrWhiteSpace(req.SessionCode))
        {
            session = await _db.AtmSessions
                .Include(s => s.AtmMachine)
                .FirstOrDefaultAsync(s => s.SessionCode == req.SessionCode.Trim());
            machine ??= session?.AtmMachine;
        }

        if (session is not null && session.ExpiresAt <= DateTime.UtcNow)
        {
            session.State = "TimedOut";
            session.EndedAt = DateTime.UtcNow;
            session.CloseReason = "Hết thời gian chờ nhập PIN.";
            if (machine is not null && machine.Status == "Serving")
            {
                machine.Status = machine.CashAvailable < 50_000m ? "OutOfCash" : "Online";
                machine.UpdatedAt = DateTime.UtcNow;
            }
            await _db.SaveChangesAsync();
            throw new ApiException("Phiên ATM đã hết giờ chờ nhập PIN. Máy đã trả thẻ.", StatusCodes.Status408RequestTimeout);
        }

        var pinAuth = new PinAuthenticator(_db);
        try
        {
            await pinAuth.VerifyAsync(new AuthVerificationContext
            {
                UserId = card.Account.UserId,
                Card = card,
                Pin = pin,
                IpAddress = ipAddress
            });
        }
        catch (ApiException)
        {
            if (card.Status == "Retained" && session is not null)
            {
                session.State = "CardRetained";
                session.EndedAt = DateTime.UtcNow;
                session.CloseReason = "Nhập sai PIN quá 3 lần — Giữ thẻ (Retained).";
                if (machine is not null && machine.Status == "Serving")
                {
                    machine.Status = machine.CashAvailable < 50_000m ? "OutOfCash" : "Online";
                    machine.UpdatedAt = DateTime.UtcNow;
                }
                await _db.SaveChangesAsync();
            }
            throw;
        }

        if (session is null && machine is not null)
        {
            if (machine.Status is "Off" or "Maintenance")
                throw new ApiException($"Máy ATM {machine.MachineCode} hiện đang {machine.Status}, không thể phục vụ.");

            session = new AtmSession
            {
                SessionCode = SecurityHelper.GenerateCode("SES"),
                AtmMachineId = machine.Id,
                AtmCardId = card.Id,
                State = "SelectingTransaction",
                StartedAt = DateTime.UtcNow,
                LastActivityAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddSeconds(SessionTimeoutSeconds)
            };
            _db.AtmSessions.Add(session);
        }
        else if (session is not null)
        {
            session.State = "SelectingTransaction";
            session.LastActivityAt = DateTime.UtcNow;
            session.ExpiresAt = DateTime.UtcNow.AddSeconds(SessionTimeoutSeconds);
        }

        if (machine is not null && machine.Status == "Online")
        {
            machine.Status = "Serving";
            machine.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();

        var todayStart = DateTime.UtcNow.Date;
        var todayWithdrawn = (await _db.Transactions
            .Where(t => t.AccountId == card.AccountId && t.Type == "AtmWithdraw" && t.Status == "Success" && t.CreatedAt >= todayStart)
            .Select(t => t.Amount)
            .ToListAsync()).Sum();

        return new AtmVerifyCardResponse
        {
            SessionCode = session?.SessionCode,
            SessionState = session?.State ?? "SelectingTransaction",
            MachineStatus = machine?.Status,
            TimeoutSecondsRemaining = SessionTimeoutSeconds,
            CardNumber = card.CardNumber,
            MaskedCardNumber = SecurityHelper.MaskCardNumber(card.CardNumber),
            AccountNumber = card.Account.AccountNumber,
            OwnerName = card.Account.User.FullName,
            Balance = card.Account.Balance,
            DailyWithdrawalLimit = card.Account.DailyWithdrawalLimit,
            RemainingDailyLimit = Math.Max(0m, card.Account.DailyWithdrawalLimit - todayWithdrawn),
            CardStatus = card.Status
        };
    }

    public async Task<AtmSessionDto> EjectCardAsync(AtmEjectCardRequest req, string? ipAddress)
    {
        var session = await _db.AtmSessions
            .Include(s => s.AtmMachine)
            .Include(s => s.AtmCard).ThenInclude(c => c!.Account)
            .FirstOrDefaultAsync(s => s.SessionCode == req.SessionCode.Trim())
            ?? throw new ApiException("Không tìm thấy phiên giao dịch ATM.", StatusCodes.Status404NotFound);

        var isTimeout = string.Equals(req.Reason, "TimedOut", StringComparison.OrdinalIgnoreCase);
        if (session.State is not ("Closed" or "TimedOut" or "CardRetained"))
        {
            session.State = isTimeout ? "TimedOut" : "Closed";
            session.EndedAt = DateTime.UtcNow;
            session.CloseReason = isTimeout ? "Hết giờ chờ thao tác trên máy ATM." : "Khách hàng kết thúc phiên và nhận lại thẻ.";
        }

        if (session.AtmMachine.Status == "Serving")
        {
            session.AtmMachine.Status = session.AtmMachine.CashAvailable < 50_000m ? "OutOfCash" : "Online";
            session.AtmMachine.UpdatedAt = DateTime.UtcNow;
        }

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = session.AtmCard?.Account.UserId,
            Action = isTimeout ? "ATM_SESSION_TIMEOUT" : "ATM_CARD_EJECTED",
            Detail = $"Phiên {session.SessionCode} tại {session.AtmMachine.MachineCode}: {session.CloseReason}",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();

        return new AtmSessionDto
        {
            SessionCode = session.SessionCode,
            AtmMachineId = session.AtmMachineId,
            MachineCode = session.AtmMachine.MachineCode,
            MachineStatus = session.AtmMachine.Status,
            SessionState = session.State,
            MaskedCardNumber = session.AtmCard is not null ? SecurityHelper.MaskCardNumber(session.AtmCard.CardNumber) : string.Empty,
            ExpiresAt = session.ExpiresAt,
            TimeoutSecondsRemaining = 0,
            Message = isTimeout
                ? "Phiên ATM hết giờ chờ. Đầu đọc thẻ đã tự động trả thẻ."
                : "Đầu đọc thẻ (CardReader) đã trả thẻ. Cảm ơn quý khách!"
        };
    }

    public Task<AtmTransactionReceiptDto> WithdrawAsync(AtmWithdrawRequest req, string? ipAddress) =>
        new AtmWithdrawalOperation(_db, req.Amount, req.IdempotencyKey, req.SimulateDispenserJam)
            .ExecuteAsync(req.MachineId, req.CardNumber, req.Pin, req.SessionCode, ipAddress);

    public Task<AtmTransactionReceiptDto> DepositAsync(AtmDepositRequest req, string? ipAddress) =>
        new AtmDepositOperation(_db, req.Amount, req.IdempotencyKey)
            .ExecuteAsync(req.MachineId, req.CardNumber, req.Pin, req.SessionCode, ipAddress);

    public Task<AtmTransactionReceiptDto> TransferAtAtmAsync(AtmTransferRequest req, string? ipAddress) =>
        new AtmTransferOperation(
                _db,
                _switchService,
                req.ToAccountNumber,
                req.TransferScope,
                req.ExternalBankCode,
                req.ExternalOwnerName,
                req.Amount,
                req.Note,
                req.IdempotencyKey)
            .ExecuteAsync(req.MachineId, req.CardNumber, req.Pin, req.SessionCode, ipAddress);

    public Task<AtmTransactionReceiptDto> InquiryAtAtmAsync(AtmInquiryRequest req, string? ipAddress) =>
        new AtmInquiryOperation(_db)
            .ExecuteAsync(req.MachineId, req.CardNumber, req.Pin, req.SessionCode, ipAddress);

    public async Task ChangePinAsync(AtmChangePinRequest req, string? ipAddress)
    {
        var terminal = new AtmTerminal();
        var cardNumber = terminal.CardReader.ReadCard(req.CardNumber);
        var currentPin = terminal.Keypad.ReadPin(req.CurrentPin);
        var newPin = terminal.Keypad.ReadPin(req.NewPin);

        var card = await _db.AtmCards
            .Include(c => c.Account).ThenInclude(a => a.User)
            .FirstOrDefaultAsync(c => c.CardNumber == cardNumber)
            ?? throw new ApiException("Không tìm thấy số thẻ ATM.", StatusCodes.Status404NotFound);

        var pinAuth = new PinAuthenticator(_db);
        await pinAuth.VerifyAsync(new AuthVerificationContext
        {
            UserId = card.Account.UserId,
            Card = card,
            Pin = currentPin,
            IpAddress = ipAddress
        });

        if (currentPin == newPin)
            throw new ApiException("Mã PIN mới phải khác mã PIN hiện tại.");

        card.PinHash = SecurityHelper.HashSecret(newPin);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = card.Account.UserId,
            Action = "ATM_CHANGE_PIN",
            Detail = $"Đổi mã PIN thẻ {SecurityHelper.MaskCardNumber(card.CardNumber)}",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
    }
}
