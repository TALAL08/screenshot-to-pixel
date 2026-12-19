namespace Ledgerly.Api.Domain;

public class Party
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "Customer";
    public string Name { get; set; } = "";
    public string? Company { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Status { get; set; } = "Active";
    public decimal OpeningBalance { get; set; }
    public DateOnly LastActivityAt { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
}
public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Category { get; set; } = "";
    public int StockQuantity { get; set; }
    public int ReorderLevel { get; set; }
    public decimal UnitPrice { get; set; }
}
public class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "Sale";
    public string Number { get; set; } = "";
    // Null for walk-in sales where no customer is recorded.
    public Guid? PartyId { get; set; }
    public Party? Party { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = "Pending";
    public decimal Total { get; set; }
    public string Description { get; set; } = "";
    public decimal Discount { get; set; }
    // Legacy column kept for schema compatibility. Always 0: money received is stored as
    // Payment rows and applied to documents through PaymentAllocation rows.
    public decimal PaidAmount { get; set; }
    public string PaymentMethod { get; set; } = "Cash";
    public string WeightNote { get; set; } = "";
    public DateTime? DeletedAt { get; set; }
    public List<DocumentItem> Items { get; set; } = [];
    public List<PaymentAllocation> Allocations { get; set; } = [];
}
public class DocumentItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }
    public decimal WeightKg { get; set; }
    public decimal UnitPrice { get; set; }
}
// Every receipt from a customer or payment to a vendor, whichever screen it came from.
// Source tells where it was entered:
//  - Order:   the "Amount received/paid" captured on the sales or purchase order form
//             (at most one live Order payment per document);
//  - Invoice: a payment recorded on one specific document from its detail window;
//  - Manual:  a payment entered on the Payment Records screen, applied FIFO.
// Order and Invoice payments are bound to SourceDocumentId and are always applied to it.
public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Reference { get; set; } = "";
    // Null only for payments on walk-in sales that have no customer.
    public Guid? PartyId { get; set; }
    public Party? Party { get; set; }
    public DateOnly PaymentDate { get; set; }
    public string Method { get; set; } = "Cash";
    public decimal Amount { get; set; }
    public string Source { get; set; } = PaymentSources.Manual;
    public Guid? SourceDocumentId { get; set; }
    public Document? SourceDocument { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }
    public List<PaymentAllocation> Allocations { get; set; } = [];
}

public static class PaymentSources
{
    public const string Order = "Order";
    public const string Invoice = "Invoice";
    public const string Manual = "Manual";
}

// The part of a payment applied to one document (DocumentId = null means the party's
// opening balance). Rows are never edited in place: a changed allocation is soft-deleted
// and replaced, so the history of how a payment was applied is kept.
public class PaymentAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public Guid? DocumentId { get; set; }
    public Document? Document { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }
}
public class Owner
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = "Owner";
    public string? Email { get; set; }
    public string? Username { get; set; }
    public string Role { get; set; } = UserRoles.Admin;
    public string PasswordHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
public static class UserRoles
{
    public const string SystemAdmin = "SystemAdmin";
    public const string Admin = "Admin";
}
public class RefreshSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}
public class BusinessSettings
{
    public int Id { get; set; } = 1;
    public string BusinessName { get; set; } = "Ledgerly";
    public string Currency { get; set; } = "PKR";
    public string Timezone { get; set; } = "Asia/Karachi";
}
public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string EntityId { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "Owner";
}
