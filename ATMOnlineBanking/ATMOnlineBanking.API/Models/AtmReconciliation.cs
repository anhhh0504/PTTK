namespace ATMOnlineBanking.API.Models;

public class AtmReconciliation
{
    public int Id { get; set; }
    public string ReconciliationCode { get; set; } = string.Empty;
    public int AtmMachineId { get; set; }
    public DateTime ReconciliationDate { get; set; }
    public decimal CoreTotalWithdrawn { get; set; }
    public decimal CoreTotalDeposited { get; set; }
    public decimal CoreTotalReversed { get; set; }
    public decimal AtmReportedCash { get; set; }
    public decimal ExpectedMachineCash { get; set; }
    public decimal DiscrepancyAmount { get; set; }
    public string Status { get; set; } = "Matched"; // Matched | Discrepancy
    public int OperatorUserId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public AtmMachine AtmMachine { get; set; } = null!;
    public User OperatorUser { get; set; } = null!;
}
