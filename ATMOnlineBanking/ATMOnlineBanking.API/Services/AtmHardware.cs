using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;

namespace ATMOnlineBanking.API.Services;

// ============================================================================
// Mô hình thành phần phần cứng ATM (Sơ đồ lớp Chương 5 & Sơ đồ triển khai - Đồ án 9)
// AtmTerminal hợp thành (Composition) từ:
// CardReader, CashDispenser, Keypad, Screen, ReceiptPrinter
// ============================================================================

public class DispenserJamException : Exception
{
    public DispenserJamException(string message) : base(message) { }
}

public class CardReader
{
    public string ReadCard(string rawCardNumber)
    {
        var normalized = (rawCardNumber ?? string.Empty).Replace(" ", "").Trim();
        if (normalized.Length < 12 || normalized.Length > 19 || !normalized.All(char.IsDigit))
            throw new ApiException("Đầu đọc thẻ (CardReader) không đọc được số thẻ hợp lệ (12-19 chữ số).");
        return normalized;
    }

    public string EjectCard(string maskedCardNumber) => $"CardReader đã nhả thẻ {maskedCardNumber} tại khe đọc thẻ.";
    public string RetainCard(string maskedCardNumber) => $"CardReader đã nuốt và giữ thẻ {maskedCardNumber} vào hộp thu hồi.";
}

public class Keypad
{
    public string ReadPin(string rawPin)
    {
        var pin = (rawPin ?? string.Empty).Trim();
        if (pin.Length != 6 || !pin.All(char.IsDigit))
            throw new ApiException("Bàn phím PIN (Keypad): Mã PIN phải gồm đúng 6 chữ số.");
        return pin;
    }
}

public class Screen
{
    public string FormatStatusMessage(string sessionState, string detail) => $"[{sessionState}] {detail}";
}

public class CashDispenser
{
    public List<CashDenominationDto> ComputeDispensePlan(List<AtmCashDenomination> cassettes, long amount)
    {
        var result = new List<CashDenominationDto>();
        var remaining = amount;
        foreach (var c in cassettes.OrderByDescending(x => x.Denomination))
        {
            if (remaining <= 0 || c.Quantity <= 0) continue;
            var need = (int)(remaining / c.Denomination);
            var take = Math.Min(need, c.Quantity);
            if (take > 0)
            {
                result.Add(new CashDenominationDto { Denomination = c.Denomination, Quantity = take });
                remaining -= (long)take * c.Denomination;
            }
        }

        if (remaining > 0)
            throw new ApiException("Cơ cấu mệnh giá trong máy ATM hiện không đủ để trả đúng số tiền này.");

        return result;
    }

    public void Dispense(List<CashDenominationDto> notes, bool simulateDispenserJam)
    {
        if (simulateDispenserJam)
        {
            throw new DispenserJamException("Cảm biến CashDispenser phát hiện kẹt tiền khi đang đẩy tiền ra khay.");
        }
    }
}

public class ReceiptPrinter
{
    public AtmTransactionReceiptDto Print(
        string referenceCode,
        AtmMachine machine,
        AtmCard card,
        string type,
        decimal amount,
        decimal balanceAfter,
        string message,
        List<CashDenominationDto>? dispensedNotes = null,
        string? relatedAccountNumber = null,
        string? reversalReferenceCode = null,
        bool idempotentReplay = false)
    {
        return new AtmTransactionReceiptDto
        {
            ReferenceCode = referenceCode,
            ReversalReferenceCode = reversalReferenceCode,
            MachineCode = machine.MachineCode,
            MachineLocation = machine.Location,
            MaskedCardNumber = SecurityHelper.MaskCardNumber(card.CardNumber),
            AccountNumber = card.Account.AccountNumber,
            RelatedAccountNumber = relatedAccountNumber,
            Type = type,
            Amount = amount,
            BalanceAfter = balanceAfter,
            Reversed = !string.IsNullOrEmpty(reversalReferenceCode),
            IdempotentReplay = idempotentReplay,
            DispensedNotes = dispensedNotes ?? new List<CashDenominationDto>(),
            CreatedAt = DateTime.UtcNow,
            Message = message
        };
    }
}

public class AtmTerminal
{
    public CardReader CardReader { get; } = new();
    public CashDispenser CashDispenser { get; } = new();
    public Keypad Keypad { get; } = new();
    public Screen Screen { get; } = new();
    public ReceiptPrinter ReceiptPrinter { get; } = new();
}
