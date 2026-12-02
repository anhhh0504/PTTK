namespace ATMOnlineBanking.API.Models;

public class AtmCashDenomination
{
    public int Id { get; set; }
    public int AtmMachineId { get; set; }
    public int Denomination { get; set; } // 500000 | 200000 | 100000 | 50000
    public int Quantity { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public AtmMachine AtmMachine { get; set; } = null!;
}
