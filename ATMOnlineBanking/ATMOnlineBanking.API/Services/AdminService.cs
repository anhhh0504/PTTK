using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

public class AdminService
{
    private readonly AppDbContext _db;

    public AdminService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync()
    {
        var todayStart = DateTime.UtcNow.Date;
        var balances = await _db.BankAccounts.Select(a => a.Balance).ToListAsync();
        var atmCashes = await _db.AtmMachines.Select(m => m.CashAvailable).ToListAsync();
        var todayTxAmounts = await _db.Transactions
            .Where(t => t.CreatedAt >= todayStart && t.Status == "Success")
            .Select(t => t.Amount)
            .ToListAsync();

        return new AdminDashboardDto
        {
            TotalUsers = await _db.Users.CountAsync(u => u.Role == "Customer"),
            ActiveUsers = await _db.Users.CountAsync(u => u.Role == "Customer" && u.Status == "Active"),
            TotalAccounts = await _db.BankAccounts.CountAsync(),
            TotalSystemBalance = balances.Sum(),
            TotalAtmMachines = await _db.AtmMachines.CountAsync(),
            OnlineAtmMachines = await _db.AtmMachines.CountAsync(m => m.Status == "Online"),
            TotalAtmCash = atmCashes.Sum(),
            TodayTransactionsCount = todayTxAmounts.Count,
            TodayTransactionsVolume = todayTxAmounts.Sum(),
            LockedCardsCount = await _db.AtmCards.CountAsync(c => c.Status == "Locked"),
            RetainedCardsCount = await _db.AtmCards.CountAsync(c => c.Status == "Retained")
        };
    }

    public async Task<List<AdminUserDto>> GetUsersAsync()
    {
        var users = await _db.Users
            .Include(u => u.BankAccounts)
                .ThenInclude(a => a.AtmCards)
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync();

        return users.Select(u => new AdminUserDto
        {
            Id = u.Id,
            Username = u.Username,
            FullName = u.FullName,
            Email = u.Email,
            Phone = u.Phone,
            IdentityNumber = u.IdentityNumber,
            Role = u.Role,
            Status = u.Status,
            CreatedAt = u.CreatedAt,
            Accounts = u.BankAccounts.Select(AccountService.MapAccount).ToList()
        }).ToList();
    }

    public async Task UpdateUserStatusAsync(int adminId, int targetUserId, string status, string? ipAddress)
    {
        if (status != "Active" && status != "Locked")
            throw new ApiException("Trạng thái người dùng phải là Active hoặc Locked.");

        var user = await _db.Users.FindAsync(targetUserId)
            ?? throw new ApiException("Không tìm thấy người dùng.", StatusCodes.Status404NotFound);

        if (user.Id == adminId && status == "Locked")
            throw new ApiException("Không thể tự khóa tài khoản quản trị đang đăng nhập.");

        user.Status = status;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "ADMIN_USER_STATUS",
            Detail = $"Đổi trạng thái user {user.Username} thành {status}",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();
    }

    public async Task UpdateAccountStatusAsync(int adminId, int accountId, string status, string? ipAddress)
    {
        if (status != "Active" && status != "Frozen" && status != "Closed")
            throw new ApiException("Trạng thái tài khoản phải là Active, Frozen hoặc Closed.");

        var account = await _db.BankAccounts.FindAsync(accountId)
            ?? throw new ApiException("Không tìm thấy tài khoản ngân hàng.", StatusCodes.Status404NotFound);

        account.Status = status;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "ADMIN_ACCOUNT_STATUS",
            Detail = $"Đổi trạng thái tài khoản {account.AccountNumber} thành {status}",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();
    }

    public async Task UnlockCardAsync(int adminId, int cardId, string? ipAddress)
    {
        var card = await _db.AtmCards.FindAsync(cardId)
            ?? throw new ApiException("Không tìm thấy thẻ ATM.", StatusCodes.Status404NotFound);

        card.Status = "Active";
        card.FailedPinAttempts = 0;

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "ADMIN_UNLOCK_CARD",
            Detail = $"Mở khóa / cấp trả thẻ ATM {SecurityHelper.MaskCardNumber(card.CardNumber)}",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();
    }

    public async Task<AtmMachineDto> CreateAtmMachineAsync(int adminId, CreateAtmMachineRequest req, string? ipAddress)
    {
        var code = req.MachineCode.Trim().ToUpperInvariant();
        if (await _db.AtmMachines.AnyAsync(m => m.MachineCode == code))
            throw new ApiException("Mã máy ATM đã tồn tại.", StatusCodes.Status409Conflict);

        var machine = new AtmMachine
        {
            MachineCode = code,
            Location = req.Location.Trim(),
            CashAvailable = req.CashAvailable,
            Status = req.CashAvailable >= 50_000m ? "Online" : "OutOfCash",
            UpdatedAt = DateTime.UtcNow
        };

        _db.AtmMachines.Add(machine);
        await _db.SaveChangesAsync();

        // Khởi tạo khay mệnh giá mặc định tương ứng với tổng tiền
        var qty500 = (int)(req.CashAvailable / 500_000m);
        _db.AtmCashDenominations.AddRange(
            new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = 500_000, Quantity = qty500 },
            new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = 200_000, Quantity = 0 },
            new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = 100_000, Quantity = 0 },
            new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = 50_000, Quantity = 0 }
        );

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "ADMIN_CREATE_ATM",
            Detail = $"Thêm máy ATM {code} tại {machine.Location}",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();

        return new AtmMachineDto
        {
            Id = machine.Id,
            MachineCode = machine.MachineCode,
            Location = machine.Location,
            CashAvailable = machine.CashAvailable,
            Status = machine.Status,
            UpdatedAt = machine.UpdatedAt
        };
    }

    public async Task<AtmMachineDto> ReplenishAtmAsync(int operatorId, int machineId, ReplenishAtmRequest req, string? ipAddress)
    {
        var machine = await _db.AtmMachines
            .Include(m => m.CashDenominations)
            .FirstOrDefaultAsync(m => m.Id == machineId)
            ?? throw new ApiException("Không tìm thấy máy ATM.", StatusCodes.Status404NotFound);

        decimal addedTotal;
        if (req.Add500k > 0 || req.Add200k > 0 || req.Add100k > 0 || req.Add50k > 0)
        {
            var map = new Dictionary<int, int>
            {
                [500_000] = req.Add500k,
                [200_000] = req.Add200k,
                [100_000] = req.Add100k,
                [50_000] = req.Add50k
            };
            addedTotal = 0m;
            foreach (var (denom, addQty) in map)
            {
                if (addQty <= 0) continue;
                var cassette = machine.CashDenominations.FirstOrDefault(c => c.Denomination == denom);
                if (cassette is null)
                {
                    cassette = new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = denom, Quantity = 0 };
                    _db.AtmCashDenominations.Add(cassette);
                }
                cassette.Quantity += addQty;
                cassette.UpdatedAt = DateTime.UtcNow;
                addedTotal += (decimal)denom * addQty;
            }
        }
        else
        {
            if (req.Amount < 50_000m || req.Amount % 50_000m != 0)
                throw new ApiException("Số tiền tiếp quỹ phải >= 50.000đ và là bội số 50.000đ.");

            addedTotal = req.Amount;
            var rem = (long)req.Amount;
            foreach (var denom in new[] { 500_000, 200_000, 100_000, 50_000 })
            {
                var qty = (int)(rem / denom);
                if (qty <= 0) continue;
                var cassette = machine.CashDenominations.FirstOrDefault(c => c.Denomination == denom);
                if (cassette is null)
                {
                    cassette = new AtmCashDenomination { AtmMachineId = machine.Id, Denomination = denom, Quantity = 0 };
                    _db.AtmCashDenominations.Add(cassette);
                }
                cassette.Quantity += qty;
                cassette.UpdatedAt = DateTime.UtcNow;
                rem -= (long)qty * denom;
            }
        }

        machine.CashAvailable += addedTotal;
        if (machine.Status == "OutOfCash" && machine.CashAvailable >= 50_000m)
            machine.Status = "Online";
        machine.UpdatedAt = DateTime.UtcNow;

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = operatorId,
            Action = "OPERATOR_REPLENISH_ATM",
            Detail = $"Tiếp quỹ {addedTotal:N0} VND cho {machine.MachineCode}. Quỹ mới: {machine.CashAvailable:N0} VND",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();

        return new AtmMachineDto
        {
            Id = machine.Id,
            MachineCode = machine.MachineCode,
            Location = machine.Location,
            CashAvailable = machine.CashAvailable,
            Status = machine.Status,
            UpdatedAt = machine.UpdatedAt,
            Denominations = machine.CashDenominations
                .OrderByDescending(d => d.Denomination)
                .Select(d => new CashDenominationDto { Denomination = d.Denomination, Quantity = d.Quantity })
                .ToList()
        };
    }

    public async Task<AtmMachineDto> UpdateAtmStatusAsync(int operatorId, int machineId, string status, string? ipAddress)
    {
        if (status != "Off" && status != "Online" && status != "Serving" && status != "Maintenance" && status != "OutOfCash")
            throw new ApiException("Trạng thái máy ATM phải là Off, Online, Serving, Maintenance hoặc OutOfCash.");

        var machine = await _db.AtmMachines
            .Include(m => m.CashDenominations)
            .FirstOrDefaultAsync(m => m.Id == machineId)
            ?? throw new ApiException("Không tìm thấy máy ATM.", StatusCodes.Status404NotFound);

        var effectiveStatus = (status == "Online" && machine.CashAvailable < 50_000m) ? "OutOfCash" : status;
        machine.Status = effectiveStatus;
        machine.UpdatedAt = DateTime.UtcNow;

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = operatorId,
            Action = "OPERATOR_ATM_STATUS",
            Detail = $"Chuyển trạng thái máy {machine.MachineCode} thành {effectiveStatus}",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();

        return new AtmMachineDto
        {
            Id = machine.Id,
            MachineCode = machine.MachineCode,
            Location = machine.Location,
            CashAvailable = machine.CashAvailable,
            Status = machine.Status,
            UpdatedAt = machine.UpdatedAt,
            Denominations = machine.CashDenominations
                .OrderByDescending(d => d.Denomination)
                .Select(d => new CashDenominationDto { Denomination = d.Denomination, Quantity = d.Quantity })
                .ToList()
        };
    }

    // Đối soát cuối ngày giữa máy ATM và Ngân hàng lõi (Đồ án 9)
    public async Task<AtmReconciliationDto> ReconcileAtmAsync(int operatorId, int machineId, ReconcileAtmRequest? req, string? ipAddress)
    {
        var machine = await _db.AtmMachines
            .Include(m => m.CashDenominations)
            .FirstOrDefaultAsync(m => m.Id == machineId)
            ?? throw new ApiException("Không tìm thấy máy ATM.", StatusCodes.Status404NotFound);

        var opUser = await _db.Users.FindAsync(operatorId)
            ?? throw new ApiException("Không tìm thấy nhân viên vận hành.", StatusCodes.Status404NotFound);

        var today = DateTime.UtcNow.Date;
        var todayTx = await _db.Transactions
            .Where(t => t.AtmMachineId == machineId && t.CreatedAt >= today)
            .ToListAsync();

        var totalWithdrawn = todayTx.Where(t => t.Type == "AtmWithdraw" && t.Status == "Success").Sum(t => t.Amount);
        var totalDeposited = todayTx.Where(t => t.Type == "AtmDeposit" && t.Status == "Success").Sum(t => t.Amount);
        var totalReversed = todayTx.Where(t => t.Type == "Reversal" && t.Status == "Success").Sum(t => t.Amount);

        var cassetteCash = machine.CashDenominations.Sum(d => (decimal)d.Denomination * d.Quantity);
        var reportedCash = req?.ReportedPhysicalCash ?? machine.CashAvailable;
        var discrepancy = reportedCash - cassetteCash;
        var status = discrepancy == 0m && machine.CashAvailable == cassetteCash ? "Matched" : "Discrepancy";

        var rec = new AtmReconciliation
        {
            ReconciliationCode = SecurityHelper.GenerateCode("REC"),
            AtmMachineId = machine.Id,
            ReconciliationDate = today,
            CoreTotalWithdrawn = totalWithdrawn,
            CoreTotalDeposited = totalDeposited,
            CoreTotalReversed = totalReversed,
            AtmReportedCash = reportedCash,
            ExpectedMachineCash = cassetteCash,
            DiscrepancyAmount = discrepancy,
            Status = status,
            OperatorUserId = operatorId,
            Note = !string.IsNullOrWhiteSpace(req?.Note)
                ? req.Note.Trim()
                : (status == "Matched"
                    ? "Số liệu quỹ ATM và khay mệnh giá khớp hoàn toàn với Ngân hàng lõi."
                    : $"Phát hiện chênh lệch {discrepancy:N0} VND giữa kiểm đếm thực tế ({reportedCash:N0}) và khay mệnh giá ({cassetteCash:N0}).")
        };

        _db.AtmReconciliations.Add(rec);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = operatorId,
            Action = "ATM_EOD_RECONCILE",
            Detail = $"Đối soát cuối ngày {machine.MachineCode}: {status} (Rút {totalWithdrawn:N0}, Nộp {totalDeposited:N0}, Đảo {totalReversed:N0})",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();

        return new AtmReconciliationDto
        {
            Id = rec.Id,
            ReconciliationCode = rec.ReconciliationCode,
            AtmMachineId = rec.AtmMachineId,
            MachineCode = machine.MachineCode,
            ReconciliationDate = rec.ReconciliationDate,
            CoreTotalWithdrawn = rec.CoreTotalWithdrawn,
            CoreTotalDeposited = rec.CoreTotalDeposited,
            CoreTotalReversed = rec.CoreTotalReversed,
            AtmReportedCash = rec.AtmReportedCash,
            ExpectedMachineCash = rec.ExpectedMachineCash,
            DiscrepancyAmount = rec.DiscrepancyAmount,
            Status = rec.Status,
            OperatorName = opUser.FullName,
            Note = rec.Note,
            CreatedAt = rec.CreatedAt
        };
    }

    public async Task<List<AtmReconciliationDto>> GetReconciliationsAsync()
    {
        return await _db.AtmReconciliations
            .Include(r => r.AtmMachine)
            .Include(r => r.OperatorUser)
            .OrderByDescending(r => r.CreatedAt)
            .Take(50)
            .Select(r => new AtmReconciliationDto
            {
                Id = r.Id,
                ReconciliationCode = r.ReconciliationCode,
                AtmMachineId = r.AtmMachineId,
                MachineCode = r.AtmMachine.MachineCode,
                ReconciliationDate = r.ReconciliationDate,
                CoreTotalWithdrawn = r.CoreTotalWithdrawn,
                CoreTotalDeposited = r.CoreTotalDeposited,
                CoreTotalReversed = r.CoreTotalReversed,
                AtmReportedCash = r.AtmReportedCash,
                ExpectedMachineCash = r.ExpectedMachineCash,
                DiscrepancyAmount = r.DiscrepancyAmount,
                Status = r.Status,
                OperatorName = r.OperatorUser.FullName,
                Note = r.Note,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<List<TransactionDto>> GetAllTransactionsAsync(int limit = 100)
    {
        return await _db.Transactions
            .Include(t => t.Account)
            .Include(t => t.AtmMachine)
            .OrderByDescending(t => t.CreatedAt)
            .Take(Math.Clamp(limit, 1, 500))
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
    }

    public async Task<List<AuditLogDto>> GetAuditLogsAsync(int limit = 100)
    {
        return await _db.AuditLogs
            .Include(l => l.User)
            .OrderByDescending(l => l.CreatedAt)
            .Take(Math.Clamp(limit, 1, 500))
            .Select(l => new AuditLogDto
            {
                Id = l.Id,
                UserId = l.UserId,
                Username = l.User != null ? l.User.Username : "System",
                Action = l.Action,
                Detail = l.Detail,
                IpAddress = l.IpAddress,
                CreatedAt = l.CreatedAt
            })
            .ToListAsync();
    }
}
