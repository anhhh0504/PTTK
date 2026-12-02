namespace ATMOnlineBanking.API.Models;

public class Transaction
{
    public int Id { get; set; }
    public string ReferenceCode { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public int AccountId { get; set; }
    public string? RelatedAccountNumber { get; set; }
    public int? AtmMachineId { get; set; }
    public string Type { get; set; } = string.Empty; // Deposit | Withdraw | TransferOut | TransferIn | InterbankOut | AtmWithdraw | AtmDeposit | AtmTransferOut | AtmInquiry | BillPayment | Reversal
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Channel { get; set; } = "Online"; // Online | Mobile | ATM | Admin
    public string? AuthMethod { get; set; } // PIN | OTP | Biometric | System
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Success"; // Success | Failed | Reversed | Timeout
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public BankAccount Account { get; set; } = null!;
    public AtmMachine? AtmMachine { get; set; }
}
