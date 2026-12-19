using System.ComponentModel.DataAnnotations;
namespace Ledgerly.Api.Contracts;

// Sign in with either an email address or a username; Username wins when both are sent.
public record LoginRequest([StringLength(200)] string? Email, [StringLength(100)] string? Username, [Required] string Password);
public record CreateUserRequest(
 [Required, StringLength(200)] string DisplayName,
 [Required, StringLength(50, MinimumLength = 3), RegularExpression("^[a-zA-Z0-9._-]+$", ErrorMessage = "Username may contain letters, numbers, dots, dashes and underscores.")] string Username,
 [EmailAddress, StringLength(200)] string? Email,
 [Required, StringLength(128, MinimumLength = 8)] string Password);
public record RefreshRequest([Required] string RefreshToken);
public record PartyRequest(
 [Required, StringLength(200)] string Name, [StringLength(200)] string? Company,
 [StringLength(50)] string? Phone,
 [Required, RegularExpression("Active|Inactive")] string Status, [Range(0, 1000000000000d)] decimal BalanceDue);
public record ProductRequest([Required, StringLength(200)] string Name,
 [Required, StringLength(100)] string Sku, [StringLength(200)] string Category,
 [Range(0, int.MaxValue)] int StockQuantity, [Range(0, int.MaxValue)] int ReorderLevel,
 [Range(0, 1000000000000d)] decimal UnitPrice);
public record DocumentItemRequest(Guid? ProductId, [Range(1, 1000000)] int Quantity,
 decimal? WeightKg, [StringLength(200)] string? WeightNote, [Range(0.01, 1000000000d)] decimal UnitPrice);
public record DocumentPaymentRequest(DateOnly PaymentDate,
 [Required, RegularExpression("Bank transfer|Card|Cash|Cheque")] string Method,
 [Range(0.01, 1000000000000d)] decimal Amount);
public record DocumentRequest(
 Guid? PartyId, [StringLength(200)] string? Description, DateOnly IssueDate, DateOnly? DueDate,
 decimal Discount, decimal PaidAmount, decimal TotalAmount,
 [Required, RegularExpression("Bank transfer|Card|Cash|Cheque")] string PaymentMethod,
 [StringLength(200)] string? WeightNote,
 [MinLength(0), MaxLength(500)] List<DocumentItemRequest>? Items);
public record DocumentItemDto(Guid Id, Guid ProductId, string ProductName, int Quantity, decimal WeightKg, decimal UnitPrice, decimal LineTotal);
public record PaymentRequest(Guid PartyId, [Required, RegularExpression("Customer|Vendor")] string PartyType,
 DateOnly PaymentDate, [Required, RegularExpression("Bank transfer|Card|Cash|Cheque")] string Method,
 [Range(0.01, 1000000000000d)] decimal Amount);
public record SettingsRequest([Required, StringLength(200)] string BusinessName,
 [Required, RegularExpression("PKR")] string Currency, [Required, StringLength(100)] string Timezone);
public class ListQuery
{
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
    [StringLength(200)] public string? Search { get; set; }
    [StringLength(40)] public string? Status { get; set; }
    [StringLength(40)] public string? SortBy { get; set; }
    [RegularExpression("asc|desc")] public string SortOrder { get; set; } = "asc";
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public bool? IncludeDeleted { get; set; }
}
public record PageResult<T>(IEnumerable<T> Items, int Total, int Page, int PageSize);
public record TokenResponse(string AccessToken, string RefreshToken, DateTime ExpiresAt);
public record LedgerEntry(Guid Id, DateOnly Date, string Description, string Reference, decimal Debit, decimal Credit, decimal Balance);
public record TransactionReportRow(Guid Id, string Kind, string Number, DateOnly Date, string Party,
 decimal Total, decimal Discount, decimal Net, decimal Paid, decimal Balance, string Status);
public record TransactionTotals(int Count, decimal Net, decimal Paid, decimal Balance);
// Difference = sales net minus purchases net for the period.
public record TransactionReportSummary(TransactionTotals Sales, TransactionTotals Purchases, decimal Difference);
public record TransactionReport(DateOnly From, DateOnly To, List<TransactionReportRow> Rows, TransactionReportSummary Summary);
public record ReportRow(Guid Id, string Label, string Detail, DateOnly Date, string Status, decimal Amount);
