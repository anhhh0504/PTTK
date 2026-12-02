namespace ATMOnlineBanking.API.Models;

public class AtmMachine
{
    public int Id { get; set; }
    public string MachineCode { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public decimal CashAvailable { get; set; }
    public string Status { get; set; } = "Online"; // Off | Online | Serving | Maintenance | OutOfCash
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<AtmCashDenomination> CashDenominations { get; set; } = new List<AtmCashDenomination>();
    public ICollection<AtmSession> Sessions { get; set; } = new List<AtmSession>();
    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
    public ICollection<AtmReconciliation> Reconciliations { get; set; } = new List<AtmReconciliation>();
}
