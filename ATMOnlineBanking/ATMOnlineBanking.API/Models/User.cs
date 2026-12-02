namespace ATMOnlineBanking.API.Models;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string IdentityNumber { get; set; } = string.Empty;
    public string Role { get; set; } = "Customer"; // Customer | Operator | Admin
    public string Status { get; set; } = "Active"; // Active | Locked
    public bool BiometricEnrolled { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<UserDevice> Devices { get; set; } = new List<UserDevice>();
    public ICollection<BankAccount> BankAccounts { get; set; } = new List<BankAccount>();
    public ICollection<Beneficiary> Beneficiaries { get; set; } = new List<Beneficiary>();
    public ICollection<SavingsDeposit> SavingsDeposits { get; set; } = new List<SavingsDeposit>();
    public ICollection<OtpCode> OtpCodes { get; set; } = new List<OtpCode>();
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
}
