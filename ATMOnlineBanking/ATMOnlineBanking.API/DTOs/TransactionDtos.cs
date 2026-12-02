namespace ATMOnlineBanking.API.DTOs;

public class TransactionDto
{
    public int Id { get; set; }
    public string ReferenceCode { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public int AccountId { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string? RelatedAccountNumber { get; set; }
    public string? AtmMachineCode { get; set; }
    public string? AtmLocation { get; set; }
    public string Type { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string? AuthMethod { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class TransactionQueryDto
{
    public int? AccountId { get; set; }
    public string? Type { get; set; }
    public string? Channel { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class PagedResultDto<T>
{
    public List<T> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => (int)Math.Ceiling((double)TotalCount / Math.Max(PageSize, 1));
}
