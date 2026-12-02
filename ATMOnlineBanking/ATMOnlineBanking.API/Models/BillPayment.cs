namespace ATMOnlineBanking.API.Models;

public class BillPayment
{
    public int Id { get; set; }
    public string BillCode { get; set; } = string.Empty;
    public int AccountId { get; set; }
    public string ProviderCode { get; set; } = string.Empty; // EVN | WATER | TELECOM | TUITION
    public string ProviderName { get; set; } = string.Empty;
    public string CustomerRef { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string AuthMethod { get; set; } = "OTP";
    public string ReferenceCode { get; set; } = string.Empty;
    public string Status { get; set; } = "Paid";
    public DateTime PaidAt { get; set; } = DateTime.UtcNow;

    public BankAccount Account { get; set; } = null!;
}
