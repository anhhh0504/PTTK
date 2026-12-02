namespace ATMOnlineBanking.API.Models;

public class AtmCard
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public string CardNumber { get; set; } = string.Empty;
    public string PinHash { get; set; } = string.Empty;
    public int FailedPinAttempts { get; set; }
    public string Status { get; set; } = "Active"; // Active | Locked | Retained | Expired
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddYears(5);

    public BankAccount Account { get; set; } = null!;
}
