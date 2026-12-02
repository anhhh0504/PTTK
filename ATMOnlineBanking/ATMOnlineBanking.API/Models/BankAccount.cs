namespace ATMOnlineBanking.API.Models;

public class BankAccount
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountType { get; set; } = "Checking"; // Checking | Savings
    public decimal Balance { get; set; }
    public string Currency { get; set; } = "VND";
    public decimal DailyTransferLimit { get; set; } = 100_000_000m;
    public decimal DailyWithdrawalLimit { get; set; } = 20_000_000m;
    public string Status { get; set; } = "Active"; // Active | Frozen | Closed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
    public ICollection<AtmCard> AtmCards { get; set; } = new List<AtmCard>();
    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
}
