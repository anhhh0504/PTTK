namespace ATMOnlineBanking.API.Models;

/// <summary>
/// Phiên giao dịch ATM (Sơ đồ trạng thái Session - Đồ án 9):
/// WaitingCard -> WaitingPin -> SelectingTransaction -> Processing -> EjectingCard -> Closed
/// Kèm nhánh lỗi: CardRetained (sai PIN 3 lần) và TimedOut (hết giờ chờ thao tác)
/// </summary>
public class AtmSession
{
    public int Id { get; set; }
    public string SessionCode { get; set; } = string.Empty;
    public int AtmMachineId { get; set; }
    public int? AtmCardId { get; set; }
    public string State { get; set; } = "WaitingCard"; // WaitingCard | WaitingPin | SelectingTransaction | Processing | EjectingCard | CardRetained | TimedOut | Closed
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddSeconds(120);
    public DateTime? EndedAt { get; set; }
    public string? CloseReason { get; set; }

    public AtmMachine AtmMachine { get; set; } = null!;
    public AtmCard? AtmCard { get; set; }
}
