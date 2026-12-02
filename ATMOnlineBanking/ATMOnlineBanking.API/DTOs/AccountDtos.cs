using System.ComponentModel.DataAnnotations;

namespace ATMOnlineBanking.API.DTOs;

public class AtmCardSummaryDto
{
    public int Id { get; set; }
    public string CardNumber { get; set; } = string.Empty;
    public string MaskedCardNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int FailedPinAttempts { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}

public class BankAccountDto
{
    public int Id { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public string Currency { get; set; } = "VND";
    public decimal DailyTransferLimit { get; set; }
    public decimal DailyWithdrawalLimit { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<AtmCardSummaryDto> Cards { get; set; } = new();
}

public class CreateAccountRequest
{
    [Required]
    public string AccountType { get; set; } = "Checking";

    [RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm đúng 6 chữ số.")]
    public string Pin { get; set; } = "123456";
}

public class DepositRequest
{
    [Range(10_000, 500_000_000, ErrorMessage = "Số tiền nạp từ 10.000đ đến 500.000.000đ.")]
    public decimal Amount { get; set; }

    [MaxLength(200)]
    public string? Description { get; set; }
}

public class UpdateLimitsRequest
{
    [Range(1_000_000, 1_000_000_000)]
    public decimal DailyTransferLimit { get; set; }

    [Range(1_000_000, 200_000_000)]
    public decimal DailyWithdrawalLimit { get; set; }
}

public class AccountLookupDto
{
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public string OwnerFullName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

public class BeneficiaryDto
{
    public int Id { get; set; }
    public string Nickname { get; set; } = string.Empty;
    public string BeneficiaryAccountNumber { get; set; } = string.Empty;
    public string BeneficiaryName { get; set; } = string.Empty;
    public string BankName { get; set; } = string.Empty;
}

public class CreateBeneficiaryRequest
{
    [Required, MaxLength(100)]
    public string Nickname { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    public string BeneficiaryAccountNumber { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    public string BeneficiaryName { get; set; } = string.Empty;

    [MaxLength(80)]
    public string BankName { get; set; } = "NovaBank";
}

public class SavingsDepositDto
{
    public int Id { get; set; }
    public string SavingsCode { get; set; } = string.Empty;
    public int SourceAccountId { get; set; }
    public string SourceAccountNumber { get; set; } = string.Empty;
    public decimal PrincipalAmount { get; set; }
    public decimal InterestRate { get; set; }
    public int TermMonths { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime MaturityDate { get; set; }
    public decimal? SettledAmount { get; set; }
    public DateTime? SettledAt { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class OpenSavingsRequest
{
    [Required]
    public int SourceAccountId { get; set; }

    [Range(1_000_000, 1_000_000_000, ErrorMessage = "Số tiền gửi tiết kiệm tối thiểu 1.000.000đ.")]
    public decimal PrincipalAmount { get; set; }

    [Range(1, 12)]
    public int TermMonths { get; set; } = 6; // 1, 3, 6, 12
}
