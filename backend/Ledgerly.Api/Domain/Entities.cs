namespace Ledgerly.Api.Domain;

public class Party
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "Customer";
    public string Name { get; set; } = "";
    public string Company { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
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
    public decimal PaidAmount { get; set; }
    public string PaymentMethod { get; set; } = "Cash";
    public string WeightNote { get; set; } = "";
    public DateTime? DeletedAt { get; set; }
    public List<DocumentItem> Items { get; set; } = [];
    public List<DocumentPayment> Payments { get; set; } = [];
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
public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Reference { get; set; } = "";
    public Guid PartyId { get; set; }
    public Party Party { get; set; } = null!;
    public DateOnly PaymentDate { get; set; }
    public string Method { get; set; } = "Cash";
    public decimal Amount { get; set; }
    public DateTime? DeletedAt { get; set; }
}

// A payment recorded against one document. Full, partial, or over-time installments all
// reduce the document's receivable/payable; party balances aggregate across these.
public class DocumentPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public DateOnly PaymentDate { get; set; }
    public string Method { get; set; } = "Cash";
    public decimal Amount { get; set; }
    public DateTime? DeletedAt { get; set; }
}
public class Owner
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = "Owner";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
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
