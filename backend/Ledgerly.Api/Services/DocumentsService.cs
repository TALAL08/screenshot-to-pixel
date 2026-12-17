using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic;
using static System.Runtime.InteropServices.JavaScript.JSType;
namespace Ledgerly.Api.Services;

// Owns the sales/purchase document lifecycle: create, edit, soft delete, and payment
// recording. Every mutation runs in a serializable transaction and writes an audit entry;
// balances are always recomputed from live (non-deleted) rows.
public class DocumentsService(LedgerlyDbContext db, WorkspaceService workspace)
{
    async Task<Party> RequireParty(Guid? id, string kind)
    {
        if (id is null)
        {
            if (kind != "Sale") throw new BusinessException("A vendor is required.");
            return null!;
        }
        var party = await workspace.GetParty(kind, id.Value);
        if (party.Status != "Active") throw new BusinessException($"{(kind == "Sale" ? "Customer" : "Vendor")} must be active.");
        return party;
    }

    static decimal PaidOf(Document d) => d.PaidAmount + d.Payments.Where(x => x.DeletedAt == null).Sum(x => x.Amount);

    async Task<Document> LoadFull(Guid id, string kind) =>
        await db.Documents.Include(x => x.Party).Include(x => x.Items).ThenInclude(i => i.Product).Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind)
        ?? throw new BusinessException("Document not found.", 404);

    public async Task<Document> Create(string kind, DocumentRequest r)
    {
        var items = r.Items ?? [];
        var hasDescriptionSale = kind == "Sale" && items.Count == 0 && !string.IsNullOrWhiteSpace(r.Description);
        if (!hasDescriptionSale && items.Count == 0) throw new BusinessException("Add at least one product line" + (kind == "Sale" ? ", or provide a description with a total." : "."));
        if (items.Count > 500 || items.Select(x => x.ProductId).Distinct().Count() != items.Count)
            throw new BusinessException("Supply 1–500 distinct products.");
        if (r.PartyId is null && kind == "Purchase") throw new BusinessException("A vendor is required.");
        if (r.PartyId is null && (!hasDescriptionSale || r.PaidAmount > 0)) throw new BusinessException("A customer is required unless this is a fully unpaid walk-in sale.");

        var date = r.IssueDate == default ? DateOnly.FromDateTime(DateTime.UtcNow) : r.IssueDate;
        if (r.DueDate < date) throw new BusinessException("The due date cannot precede the document date.");
        var discount = BusinessRules.Money(r.Discount);
        if (discount < 0) throw new BusinessException("Discount cannot be negative.");

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var party = await RequireParty(r.PartyId, kind == "Sale" ? "Customer" : "Vendor");
        var d = new Document
        {
            Kind = kind,
            Number = $"{(kind == "Sale" ? "INV" : "PO")}-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            Party = party,
            Date = date,
            DueDate = !r.DueDate.HasValue ? date.AddDays(7) : r.DueDate.Value,
            Description = (r.Description ?? "").Trim(),
            Discount = discount,
            PaymentMethod = r.PaymentMethod,
            WeightNote = (r.WeightNote ?? "").Trim(),
            Status = kind == "Sale" ? "Pending" : "Ordered"
        };

        decimal total = 0;
        foreach (var item in items)
        {
            if (item.ProductId is null) throw new BusinessException("Every product line needs a product.");
            var product = await workspace.GetProduct(item.ProductId.Value);
            var price = BusinessRules.Money(item.UnitPrice);
            if (price <= 0) throw new BusinessException("Item prices must be positive.");
            var line = BusinessRules.Money(item.Quantity * price);
            total += line;
            if (kind == "Sale")
            {
                BusinessRules.CheckStock(product.StockQuantity, item.Quantity);
                product.StockQuantity -= item.Quantity;
            }
            d.Items.Add(new DocumentItem { Product = product, Quantity = item.Quantity, WeightKg = item.WeightKg ?? 0, UnitPrice = price });
        }
        if (total > 0 && discount >= total) throw new BusinessException("Discount must be less than the item total.");

        d.Total = total;
        if (r.PaidAmount > 0)
        {
            var paid = BusinessRules.Money(r.PaidAmount);
            if (paid > BusinessRules.Money(total - discount)) throw new BusinessException("The amount paid cannot exceed the grand total.");
            d.Payments.Add(new DocumentPayment { PaymentDate = date, Method = r.PaymentMethod, Amount = paid });
        }
        if (party is not null) party.LastActivityAt = date > party.LastActivityAt ? date : party.LastActivityAt;
        db.Documents.Add(d);
        workspace.Audit("Created", kind, d.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return d;
    }

    public async Task<Document> Update(string kind, Guid id, DocumentRequest r)
    {
        var items = r.Items ?? [];
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, kind);
        if (d.DeletedAt is not null) throw new BusinessException("A deleted document cannot be edited.", 409);
        if (r.PartyId is null && kind == "Purchase") throw new BusinessException("A vendor is required.");

        // Stock is rolled back to the saved snapshot and re-applied from the edited lines.
        foreach (var old in d.Items)
        {
            var product = await workspace.GetProduct(old.ProductId);
            if (kind == "Sale") product.StockQuantity += old.Quantity;
        }
        d.Items.Clear();

        var party = await RequireParty(r.PartyId, kind == "Sale" ? "Customer" : "Vendor");
        if (party is not null) d.Party = party;
        d.Date = r.IssueDate == default ? d.Date : r.IssueDate;
        if (r.DueDate < d.Date) throw new BusinessException("The due date cannot precede the document date.");
        d.DueDate = !r.DueDate.HasValue ? d.DueDate : r.DueDate.Value;
        d.Description = (r.Description ?? "").Trim();
        d.Discount = BusinessRules.Money(r.Discount);
        d.PaymentMethod = r.PaymentMethod;
        d.WeightNote = (r.WeightNote ?? "").Trim();

        decimal total = 0;
        foreach (var item in items)
        {
            if (item.ProductId is null) throw new BusinessException("Every product line needs a product.");
            var product = await workspace.GetProduct(item.ProductId.Value);
            var price = BusinessRules.Money(item.UnitPrice);
            if (price <= 0) throw new BusinessException("Item prices must be positive.");
            var line = BusinessRules.Money(item.Quantity * price);
            total += line;
            if (kind == "Sale")
            {
                BusinessRules.CheckStock(product.StockQuantity, item.Quantity);
                product.StockQuantity -= item.Quantity;
            }
            d.Items.Add(new DocumentItem { Product = product, Quantity = item.Quantity, WeightKg = item.WeightKg ?? 0, UnitPrice = price });
        }
        var hasDescriptionSale = kind == "Sale" && items.Count == 0 && !string.IsNullOrWhiteSpace(d.Description);
        if (!hasDescriptionSale && items.Count == 0) throw new BusinessException("Add at least one product line" + (kind == "Sale" ? ", or provide a description with a total." : "."));
        if (total > 0 && d.Discount >= total) throw new BusinessException("Discount must be less than the item total.");

        // Description-only sales carry the amount in Total with no item lines.
        if (hasDescriptionSale)
        {
            total = BusinessRules.Money(r.TotalAmount);
            if (total <= 0) throw new BusinessException("A description-only sale needs an amount greater than zero.");
        }
        d.Total = total;
        d.PaidAmount = 0;
        foreach (var oldPayment in d.Payments.Where(x => x.DeletedAt == null)) oldPayment.DeletedAt = null;

        var existingPaid = PaidOf(d);
        var newPaid = BusinessRules.Money(r.PaidAmount);
        var grand = BusinessRules.Money(total - d.Discount);
        if (newPaid > grand) throw new BusinessException("The amount paid cannot exceed the grand total.");
        if (newPaid != existingPaid)
        {
            if (existingPaid > 0)
            {
                var first = d.Payments.FirstOrDefault(x => x.DeletedAt == null);
                if (first is not null) first.Amount = newPaid;
            }
            else if (newPaid > 0)
            {
                d.Payments.Add(new DocumentPayment { PaymentDate = d.Date, Method = r.PaymentMethod, Amount = newPaid });
            }
        }
        if (party is not null) party.LastActivityAt = d.Date > party.LastActivityAt ? d.Date : party.LastActivityAt;
        workspace.Audit("Updated", kind, d.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return d;
    }

    public async Task SoftDelete(string kind, Guid id)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, kind);
        if (d.DeletedAt is not null) throw new BusinessException("This document is already deleted.", 409);
        if (kind == "Sale")
            foreach (var item in d.Items)
            {
                var product = await workspace.GetProduct(item.ProductId);
                product.StockQuantity += item.Quantity;
            }
        d.DeletedAt = DateTime.UtcNow;
        workspace.Audit("Deleted", kind, d.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task<Document> RecordPayment(string kind, Guid id, DocumentPaymentRequest r)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, kind);
        if (d.DeletedAt is not null) throw new BusinessException("A deleted document cannot take payments.", 409);
        if (r.PaymentDate > DateOnly.FromDateTime(DateTime.UtcNow)) throw new BusinessException("The payment date cannot be in the future.");
        var paid = PaidOf(d);
        var grand = BusinessRules.Money(d.Total - d.Discount);
        var amount = BusinessRules.Money(r.Amount);
        if (paid + amount > grand) throw new BusinessException($"The most outstanding is {grand - paid:0.00}.");
        d.Payments.Add(new DocumentPayment { PaymentDate = r.PaymentDate, Method = r.Method, Amount = amount });
        workspace.Audit("Payment recorded", kind, d.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return d;
    }

    public async Task<Document> LoadFullPublic(string kind, Guid id) => await LoadFull(id, kind);

    public async Task<object> DocumentDto(string kind, Document d)
    {
        var paid = PaidOf(d);
        var grandTotal = BusinessRules.Money(d.Total - d.Discount);
        var status = StatusOf(d, paid);
        return kind == "Sale" ? (object)new
        {
            d.Id, InvoiceNumber = d.Number, CustomerId = d.PartyId, CustomerName = d.Party?.Name ?? "Walk-in customer",
            IssueDate = d.Date, d.DueDate, d.Description, ItemCount = d.Items.Count, Status = status, d.Discount,
            GrandTotal = grandTotal, AmountPaid = paid, Receivable = BusinessRules.Money(grandTotal - paid), d.Total,
            d.PaymentMethod, d.DeletedAt, d.WeightNote,
            Items = d.Items.Select(i => new DocumentItemDto(i.Id, i.ProductId, i.Product.Name, i.Quantity, i.WeightKg, i.UnitPrice, BusinessRules.Money(i.Quantity * i.UnitPrice)))
        } : new
        {
            d.Id, PurchaseNumber = d.Number, VendorId = d.PartyId, VendorName = d.Party?.Name ?? "",
            OrderDate = d.Date, d.DueDate, d.Description, ItemCount = d.Items.Count, Status = status, d.Discount,
            GrandTotal = grandTotal, AmountPaid = paid, Payable = BusinessRules.Money(grandTotal - paid), d.Total,
            d.PaymentMethod, d.DeletedAt, d.WeightNote,
            Items = d.Items.Select(i => new DocumentItemDto(i.Id, i.ProductId, i.Product.Name, i.Quantity, i.WeightKg, i.UnitPrice, BusinessRules.Money(i.Quantity * i.UnitPrice)))
        };
    }

    static string StatusOf(Document d, decimal paid)
    {
        if (paid >= d.Total && d.Total > 0) return "Paid";
        if (paid > 0) return "Partially Paid";
        return d.DueDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Overdue" : "Unpaid";
    }

    public async Task<Document> ReceiveAsync(Guid id)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, "Purchase");
        if (d.DeletedAt is not null) throw new BusinessException("A deleted purchase cannot be received.", 409);
        if (d.Status == "Received") throw new BusinessException("Purchase was already received.", 409);
        foreach (var item in d.Items) { var product = await workspace.GetProduct(item.ProductId); product.StockQuantity = checked(product.StockQuantity + item.Quantity); }
        d.Status = "Received"; workspace.Audit("Received", "Purchase", d.Id); await db.SaveChangesAsync(); await tx.CommitAsync(); return d;
    }
}
