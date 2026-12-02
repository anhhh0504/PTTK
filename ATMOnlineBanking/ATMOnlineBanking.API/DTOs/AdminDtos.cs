using System.ComponentModel.DataAnnotations;

namespace ATMOnlineBanking.API.DTOs;

public class AdminDashboardDto
{
    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int TotalAccounts { get; set; }
    public decimal TotalSystemBalance { get; set; }
    public int TotalAtmMachines { get; set; }
    public int OnlineAtmMachines { get; set; }
    public decimal TotalAtmCash { get; set; }
    public int TodayTransactionsCount { get; set; }
    public decimal TodayTransactionsVolume { get; set; }
    public int LockedCardsCount { get; set; }
    public int RetainedCardsCount { get; set; }
}

public class AdminUserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string IdentityNumber { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<BankAccountDto> Accounts { get; set; } = new();
}

public class UpdateStatusRequest
{
    [Required]
    public string Status { get; set; } = string.Empty;
}

public class CreateAtmMachineRequest
{
    [Required, MaxLength(30)]
    public string MachineCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Location { get; set; } = string.Empty;

    [Range(0, 2_000_000_000)]
    public decimal CashAvailable { get; set; } = 100_000_000m;
}

public class ReplenishAtmRequest
{
    [Range(0, 1_000_000_000)]
    public decimal Amount { get; set; }

    public int Add500k { get; set; }
    public int Add200k { get; set; }
    public int Add100k { get; set; }
    public int Add50k { get; set; }
}

public class ReconcileAtmRequest
{
    public decimal? ReportedPhysicalCash { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }
}

public class AtmReconciliationDto
{
    public int Id { get; set; }
    public string ReconciliationCode { get; set; } = string.Empty;
    public int AtmMachineId { get; set; }
    public string MachineCode { get; set; } = string.Empty;
    public DateTime ReconciliationDate { get; set; }
    public decimal CoreTotalWithdrawn { get; set; }
    public decimal CoreTotalDeposited { get; set; }
    public decimal CoreTotalReversed { get; set; }
    public decimal AtmReportedCash { get; set; }
    public decimal ExpectedMachineCash { get; set; }
    public decimal DiscrepancyAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string OperatorName { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLogDto
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}
