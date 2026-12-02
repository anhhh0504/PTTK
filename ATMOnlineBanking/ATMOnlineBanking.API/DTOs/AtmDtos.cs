using System.ComponentModel.DataAnnotations;

namespace ATMOnlineBanking.API.DTOs;

public class CashDenominationDto
{
    public int Denomination { get; set; }
    public int Quantity { get; set; }
}

public class AtmMachineDto
{
    public int Id { get; set; }
    public string MachineCode { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public decimal CashAvailable { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public List<CashDenominationDto> Denominations { get; set; } = new();
}

public class AtmInsertCardRequest
{
    [Required]
    public int MachineId { get; set; }

    [Required]
    public string CardNumber { get; set; } = string.Empty;
}

public class AtmSessionVerifyPinRequest
{
    [Required]
    public string SessionCode { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm 6 chữ số.")]
    public string Pin { get; set; } = string.Empty;
}

public class AtmEjectCardRequest
{
    [Required]
    public string SessionCode { get; set; } = string.Empty;

    public string Reason { get; set; } = "CustomerCompleted"; // CustomerCompleted | TimedOut
}

public class AtmSessionDto
{
    public string SessionCode { get; set; } = string.Empty;
    public int AtmMachineId { get; set; }
    public string MachineCode { get; set; } = string.Empty;
    public string MachineStatus { get; set; } = string.Empty;
    public string SessionState { get; set; } = string.Empty;
    public string MaskedCardNumber { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public int TimeoutSecondsRemaining { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class AtmVerifyCardRequest
{
    [Required]
    public string CardNumber { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm 6 chữ số.")]
    public string Pin { get; set; } = string.Empty;

    public int? MachineId { get; set; }
    public string? SessionCode { get; set; }
}

public class AtmVerifyCardResponse
{
    public string? SessionCode { get; set; }
    public string? SessionState { get; set; }
    public string? MachineStatus { get; set; }
    public int TimeoutSecondsRemaining { get; set; }
    public string CardNumber { get; set; } = string.Empty;
    public string MaskedCardNumber { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public decimal DailyWithdrawalLimit { get; set; }
    public decimal RemainingDailyLimit { get; set; }
    public string CardStatus { get; set; } = string.Empty;
}

public class AtmWithdrawRequest
{
    [Required]
    public int MachineId { get; set; }

    [Required]
    public string CardNumber { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm 6 chữ số.")]
    public string Pin { get; set; } = string.Empty;

    [Range(50_000, 20_000_000, ErrorMessage = "Số tiền rút từ 50.000đ đến 20.000.000đ.")]
    public decimal Amount { get; set; }

    public string? SessionCode { get; set; }
    public string? IdempotencyKey { get; set; }

    /// <summary>
    /// Mô phỏng lỗi khay nhả tiền ATM kẹt để kiểm chứng cơ chế gửi lệnh đảo giao dịch (Reversal)
    /// </summary>
    public bool SimulateDispenserJam { get; set; }
}

public class AtmDepositRequest
{
    [Required]
    public int MachineId { get; set; }

    [Required]
    public string CardNumber { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm 6 chữ số.")]
    public string Pin { get; set; } = string.Empty;

    [Range(50_000, 100_000_000, ErrorMessage = "Số tiền nộp từ 50.000đ đến 100.000.000đ.")]
    public decimal Amount { get; set; }

    public string? SessionCode { get; set; }
    public string? IdempotencyKey { get; set; }
}

public class AtmTransferRequest
{
    [Required]
    public int MachineId { get; set; }

    [Required]
    public string CardNumber { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm 6 chữ số.")]
    public string Pin { get; set; } = string.Empty;

    [Required]
    public string ToAccountNumber { get; set; } = string.Empty;

    public string TransferScope { get; set; } = "Internal"; // Internal | Interbank
    public string? ExternalBankCode { get; set; }
    public string? ExternalOwnerName { get; set; }

    [Range(10_000, 50_000_000, ErrorMessage = "Số tiền chuyển tại ATM từ 10.000đ đến 50.000.000đ.")]
    public decimal Amount { get; set; }

    [MaxLength(200)]
    public string Note { get; set; } = "Chuyển khoản tại cây ATM";

    public string? SessionCode { get; set; }
    public string? IdempotencyKey { get; set; }
}

public class AtmInquiryRequest
{
    [Required]
    public int MachineId { get; set; }

    [Required]
    public string CardNumber { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN phải gồm 6 chữ số.")]
    public string Pin { get; set; } = string.Empty;

    public string? SessionCode { get; set; }
}

public class AtmChangePinRequest
{
    [Required]
    public string CardNumber { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$")]
    public string CurrentPin { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Mã PIN mới phải gồm đúng 6 chữ số.")]
    public string NewPin { get; set; } = string.Empty;
}

public class AtmTransactionReceiptDto
{
    public string ReferenceCode { get; set; } = string.Empty;
    public string? ReversalReferenceCode { get; set; }
    public string MachineCode { get; set; } = string.Empty;
    public string MachineLocation { get; set; } = string.Empty;
    public string MaskedCardNumber { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string? RelatedAccountNumber { get; set; }
    public string Type { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public bool Reversed { get; set; }
    public bool IdempotentReplay { get; set; }
    public string? SessionCode { get; set; }
    public string? SessionState { get; set; }
    public string? MachineStatus { get; set; }
    public List<CashDenominationDto> DispensedNotes { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public string Message { get; set; } = string.Empty;
}
