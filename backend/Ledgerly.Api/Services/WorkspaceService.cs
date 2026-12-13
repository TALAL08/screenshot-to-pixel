using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

public class WorkspaceService(LedgerlyDbContext db)
{
    public IQueryable<Party> Parties(string kind) => db.Parties.Where(x => x.Kind == kind);
    // Live balances count only non-deleted documents and payments.
    public Task<decimal> Balance(Guid id) => db.Parties.Where(p => p.Id == id).Select(p =>
     p.OpeningBalance + (db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null).Sum(x => (decimal?)x.Total) ?? 0)
     - (db.Payments.Where(x => x.PartyId == id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)
     - (db.DocumentPayments.Where(x => x.Document.PartyId == id && x.DeletedAt == null && x.Document.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)).SingleAsync();
    public void Audit(string action, string entity, Guid id) => db.AuditLogs.Add(new AuditLog { Action = action, Entity = entity, EntityId = id.ToString() });
    public async Task<object> PartyDto(Party p)
    {
        var balance = await Balance(p.Id);
        return p.Kind == "Customer" ? (object)new { p.Id, p.Name, p.Company, p.Email, p.Phone, p.Status, BalanceDue = balance, LastOrderAt = p.LastActivityAt }
         : new { p.Id, p.Name, p.Company, p.Email, p.Phone, p.Status, BalanceDue = balance, LastPurchaseAt = p.LastActivityAt };
    }
    public static object ProductDto(Product p) => new { p.Id, p.Name, p.Sku, p.Category, p.StockQuantity, p.ReorderLevel, p.UnitPrice, Status = BusinessRules.StockStatus(p.StockQuantity, p.ReorderLevel) };
    public async Task<Party> GetParty(string kind, Guid id) => await Parties(kind).SingleOrDefaultAsync(x => x.Id == id) ?? throw new BusinessException("Party not found.", 404);
    public async Task<Product> GetProduct(Guid id) => await db.Products.SingleOrDefaultAsync(x => x.Id == id) ?? throw new BusinessException("Product not found.", 404);
    public async Task<Party> SaveParty(string kind, Guid? id, PartyRequest r)
    {
        var p = id is null ? new Party { Kind = kind, OpeningBalance = BusinessRules.Money(r.BalanceDue) } : await GetParty(kind, id.Value);
        if (id is not null && r.BalanceDue != await Balance(p.Id)) throw new BusinessException("Balance is calculated from invoices and payments; it cannot be edited.");
        p.Name = r.Name.Trim(); p.Company = r.Company.Trim(); p.Email = r.Email.Trim(); p.Phone = r.Phone.Trim(); p.Status = r.Status;
        if (id is null) { p.LastActivityAt = r.LastOrderAt ?? r.LastPurchaseAt ?? DateOnly.FromDateTime(DateTime.UtcNow); db.Parties.Add(p); }
        Audit(id is null ? "Created" : "Updated", kind, p.Id); await db.SaveChangesAsync(); return p;
    }
    public async Task DeleteParty(string kind, Guid id)
    {
        var p = await GetParty(kind, id);
        if (p.OpeningBalance != 0 || await db.Documents.AnyAsync(x => x.PartyId == id) || await db.Payments.AnyAsync(x => x.PartyId == id))
            throw new BusinessException("A party with accounting history cannot be deleted; mark it inactive instead.", 409);
        db.Parties.Remove(p); Audit("Deleted", kind, id); await db.SaveChangesAsync();
    }
    public async Task<Product> SaveProduct(Guid? id, ProductRequest r)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var p = id is null ? new Product() : await GetProduct(id.Value);
        if (await db.Products.AnyAsync(x => x.Sku == r.Sku.Trim() && x.Id != p.Id)) throw new BusinessException("SKU already exists.", 409);
        p.Name = r.Name.Trim(); p.Sku = r.Sku.Trim(); p.Category = r.Category.Trim(); p.StockQuantity = r.StockQuantity; p.ReorderLevel = r.ReorderLevel; p.UnitPrice = BusinessRules.Money(r.UnitPrice);
        if (id is null) db.Products.Add(p);
        Audit(id is null ? "Created" : "Updated", "Product", p.Id); await db.SaveChangesAsync(); await tx.CommitAsync(); return p;
    }
    public async Task DeleteProduct(Guid id)
    {
        var p = await GetProduct(id);
        if (await db.DocumentItems.AnyAsync(x => x.ProductId == id && x.Document.DeletedAt == null)) throw new BusinessException("A product with active accounting history cannot be deleted.", 409);
        db.Products.Remove(p); Audit("Deleted", "Product", id); await db.SaveChangesAsync();
    }
    public async Task<Document> GetDocument(string kind, Guid id) => await db.Documents.Include(x => x.Party).Include(x => x.Items).Include(x => x.Payments).SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind) ?? throw new BusinessException("Document not found.", 404);
    public async Task<string> SaleStatus(Document d)
    {
        var paid = d.PaidAmount + (db.DocumentPayments.Where(x => x.DocumentId == d.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0);
        if (paid >= d.Total) return "Paid";
        if (paid > 0) return "Partially Paid";
        return d.DueDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Overdue" : "Unpaid";
    }
    public string PurchaseStatus(Document d)
    {
        var paid = d.PaidAmount + (db.DocumentPayments.Where(x => x.DocumentId == d.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0);
        if (paid >= d.Total) return "Paid";
        if (paid > 0) return "Partially Paid";
        return d.DueDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Overdue" : "Unpaid";
    }
    public async Task<object> DocumentDto(Document d)
    {
        var paid = d.PaidAmount + d.Payments.Where(x => x.DeletedAt == null).Sum(x => x.Amount);
        var grandTotal = BusinessRules.Money(d.Total - d.Discount);
        var status = d.Kind == "Sale" ? await SaleStatus(d) : PurchaseStatus(d);
        var balance = d.PartyId == Guid.Empty ? 0 : await Balance(d.PartyId);
        return d.Kind == "Sale" ? (object)new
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
    public static async Task<PageResult<T>> Page<T>(IQueryable<T> query, ListQuery q)
    {
        var count = await query.CountAsync(); var rows = await query.Skip(checked((q.Page - 1) * q.PageSize)).Take(q.PageSize).ToListAsync();
        return new(rows, count, q.Page, q.PageSize);
    }
}
