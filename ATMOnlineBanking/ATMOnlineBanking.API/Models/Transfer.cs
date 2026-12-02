namespace ATMOnlineBanking.API.Models;

public class Transfer
{
    public int Id { get; set; }
    public string TransferCode { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public int FromAccountId { get; set; }
    public int? ToAccountId { get; set; }
    public string? ExternalBankCode { get; set; }
    public string? ExternalAccountNumber { get; set; }
    public string? ExternalOwnerName { get; set; }
    public string TransferScope { get; set; } = "Internal"; // Internal | Interbank
    public decimal Amount { get; set; }
    public decimal Fee { get; set; }
    public string AuthMethod { get; set; } = "OTP"; // PIN | OTP | Biometric
    public string? DeviceId { get; set; }
    public string Note { get; set; } = string.Empty;
    public string Status { get; set; } = "Completed"; // Completed | Failed | Timeout | Reversed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public BankAccount FromAccount { get; set; } = null!;
    public BankAccount? ToAccount { get; set; }
}
