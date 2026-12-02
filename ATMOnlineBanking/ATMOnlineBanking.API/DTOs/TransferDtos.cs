using System.ComponentModel.DataAnnotations;

namespace ATMOnlineBanking.API.DTOs;

public class AuthMethodEvaluationRequest
{
    [Required]
    public string FromAccountNumber { get; set; } = string.Empty;

    [Range(1_000, 500_000_000)]
    public decimal Amount { get; set; }

    public string DeviceId { get; set; } = "WEB-DEFAULT";
    public string DeviceName { get; set; } = "Trình duyệt Web";
    public string Purpose { get; set; } = "Transfer";
}

public class AuthMethodEvaluationResponse
{
    public string RequiredMethod { get; set; } = "OTP"; // OTP | Biometric
    public string Reason { get; set; } = string.Empty;
    public bool IsNewDevice { get; set; }
    public bool ExceedsSingleLimit { get; set; }
    public bool ExceedsDailyLimit { get; set; }
    public decimal SingleTxThreshold { get; set; }
    public decimal DailyTotalThreshold { get; set; }
    public decimal TodayTotalBefore { get; set; }
    public decimal TodayTotalAfter { get; set; }
    public int OtpTtlSeconds { get; set; }
    public string? DemoOtpCode { get; set; }
}

public class InterbankLookupDto
{
    public string BankCode { get; set; } = string.Empty;
    public string BankName { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string OwnerFullName { get; set; } = string.Empty;
    public string SwitchNetwork { get; set; } = "NAPAS 24/7";
}

public class CreateTransferRequest
{
    [Required]
    public string FromAccountNumber { get; set; } = string.Empty;

    [Required]
    public string ToAccountNumber { get; set; } = string.Empty;

    public string TransferScope { get; set; } = "Internal"; // Internal | Interbank
    public string? ExternalBankCode { get; set; }
    public string? ExternalOwnerName { get; set; }

    [Range(1_000, 500_000_000, ErrorMessage = "Số tiền chuyển từ 1.000đ đến 500.000.000đ.")]
    public decimal Amount { get; set; }

    [MaxLength(250)]
    public string Note { get; set; } = "Chuyển khoản trực tuyến";

    public string? IdempotencyKey { get; set; }
    public string DeviceId { get; set; } = "WEB-DEFAULT";
    public string DeviceName { get; set; } = "Trình duyệt Web";
    public string? AuthMethod { get; set; } // OTP | Biometric
    public string? OtpCode { get; set; }
    public bool BiometricVerified { get; set; }
    public string? BiometricToken { get; set; }
    public bool SimulateCoreTimeout { get; set; }
}

public class TransferDto
{
    public int Id { get; set; }
    public string TransferCode { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public string TransferScope { get; set; } = "Internal";
    public string FromAccountNumber { get; set; } = string.Empty;
    public string FromOwnerName { get; set; } = string.Empty;
    public string ToAccountNumber { get; set; } = string.Empty;
    public string ToOwnerName { get; set; } = string.Empty;
    public string? ExternalBankCode { get; set; }
    public decimal Amount { get; set; }
    public decimal Fee { get; set; }
    public decimal BalanceAfter { get; set; }
    public string AuthMethod { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IdempotentReplay { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CreateBillPaymentRequest
{
    [Required]
    public string FromAccountNumber { get; set; } = string.Empty;

    [Required]
    public string ProviderCode { get; set; } = "EVN"; // EVN | WATER | TELECOM | TUITION

    [Required, MaxLength(50)]
    public string CustomerRef { get; set; } = string.Empty;

    [Range(10_000, 100_000_000)]
    public decimal Amount { get; set; }

    public string? IdempotencyKey { get; set; }
    public string DeviceId { get; set; } = "WEB-DEFAULT";
    public string? OtpCode { get; set; }
    public bool BiometricVerified { get; set; }
    public string? BiometricToken { get; set; }
}

public class BillPaymentDto
{
    public int Id { get; set; }
    public string BillCode { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string ProviderCode { get; set; } = string.Empty;
    public string ProviderName { get; set; } = string.Empty;
    public string CustomerRef { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string AuthMethod { get; set; } = string.Empty;
    public string ReferenceCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime PaidAt { get; set; }
}
