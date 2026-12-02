namespace ATMOnlineBanking.API.Models;

public class SavingsDeposit
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int SourceAccountId { get; set; }
    public string SavingsCode { get; set; } = string.Empty;
    public decimal PrincipalAmount { get; set; }
    public decimal InterestRate { get; set; }
    public int TermMonths { get; set; } // 1 | 3 | 6 | 12
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime MaturityDate { get; set; }
    public decimal? SettledAmount { get; set; }
    public DateTime? SettledAt { get; set; }
    public string Status { get; set; } = "Active"; // Active | Settled

    public User User { get; set; } = null!;
    public BankAccount SourceAccount { get; set; } = null!;
}
