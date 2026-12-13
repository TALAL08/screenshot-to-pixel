using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

public class WorkspaceService(LedgerlyDbContext db)
{
    public IQueryable<Party> Parties(string kind) => db.Parties.Where(x => x.Kind == kind);
    public Task<decimal> Balance(Guid id) => db.Parties.Where(p => p.Id == id).Select(p =>
     p.OpeningBalance + (db.Documents.Where(x => x.PartyId == id).Sum(x => (decimal?)x.Total) ?? 0)
     - (db.Payments.Where(x => x.PartyId == id).Sum(x => (decimal?)x.Amount) ?? 0)).SingleAsync();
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
        if (await db.Documents.AnyAsync(x => x.Items.Any(i => i.ProductId == id))) throw new BusinessException("A product with accounting history cannot be deleted.", 409);
        db.Products.Remove(p); Audit("Deleted", "Product", id); await db.SaveChangesAsync();
    }
    public async Task<Document> GetDocument(string kind, Guid id) => await db.Documents.Include(x => x.Party).Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind) ?? throw new BusinessException("Document not found.", 404);
    public async Task<string> SaleStatus(Document d)
    {
        var paid = await db.Payments.Where(x => x.PartyId == d.PartyId).SumAsync(x => (decimal?)x.Amount) ?? 0;
        var opening = d.Party.OpeningBalance;
        var prior = await db.Documents.Where(x => x.Kind == "Sale" && x.PartyId == d.PartyId && (x.Date < d.Date || (x.Date == d.Date && x.Number.CompareTo(d.Number) < 0))).SumAsync(x => (decimal?)x.Total) ?? 0;
        if (paid >= opening + prior + d.Total) return "Paid";
        return d.DueDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Overdue" : "Pending";
    }
    public async Task<object> DocumentDto(Document d)
    {
        var status = d.Kind == "Sale" ? await SaleStatus(d) : d.Status == "Ordered" && d.DueDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Overdue" : d.Status;
        return d.Kind == "Sale" ? (object)new { d.Id, InvoiceNumber = d.Number, CustomerId = d.PartyId, CustomerName = d.Party.Name, IssueDate = d.Date, DueDate = d.DueDate, ItemCount = d.Items.Count, Status = status, d.Total }
         : new { d.Id, PurchaseNumber = d.Number, VendorId = d.PartyId, VendorName = d.Party.Name, OrderDate = d.Date, ExpectedAt = d.DueDate, ItemCount = d.Items.Count, Status = status, d.Total };
    }
    public async Task<Document> CreateDocument(string kind, Guid partyId, DateOnly date, DateOnly due, List<(Guid ProductId, int Quantity, decimal Price)> items)
    {
        if (date == default || due < date) throw new BusinessException("Dates must be valid and due date cannot precede the document date.");
        if (items.Count == 0 || items.Count > 500 || items.Select(x => x.ProductId).Distinct().Count() != items.Count) throw new BusinessException("Supply 1–500 distinct products.");
        if (items.Any(x => BusinessRules.Money(x.Price) != x.Price)) throw new BusinessException("Item prices must use at most two decimal places.");
        var total = BusinessRules.Total(items.Select(x => (x.Quantity, x.Price)));
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var party = await GetParty(kind == "Sale" ? "Customer" : "Vendor", partyId);
        if (party.Status != "Active") throw new BusinessException("Party must be active.");
        var d = new Document { Kind = kind, Number = $"{(kind == "Sale" ? "INV" : "PO")}-{Guid.NewGuid():N}", Party = party, Date = date, DueDate = due, Total = total, Status = kind == "Sale" ? "Pending" : "Ordered" };
        foreach (var item in items)
        {
            var product = await GetProduct(item.ProductId);
            if (kind == "Sale") { BusinessRules.CheckStock(product.StockQuantity, item.Quantity); product.StockQuantity -= item.Quantity; }
            d.Items.Add(new DocumentItem { Product = product, Quantity = item.Quantity, UnitPrice = item.Price });
        }
        party.LastActivityAt = date > party.LastActivityAt ? date : party.LastActivityAt;
        db.Documents.Add(d); Audit("Created", kind, d.Id); await db.SaveChangesAsync(); await tx.CommitAsync(); return d;
    }
    public async Task<Document> Receive(Guid id)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await GetDocument("Purchase", id);
        if (d.Status == "Received") throw new BusinessException("Purchase was already received.", 409);
        foreach (var item in d.Items) { var product = await GetProduct(item.ProductId); product.StockQuantity = checked(product.StockQuantity + item.Quantity); }
        d.Status = "Received"; Audit("Received", "Purchase", id); await db.SaveChangesAsync(); await tx.CommitAsync(); return d;
    }
    public static object PaymentDto(Payment p) => new { p.Id, p.Reference, PartyName = p.Party.Name, PartyType = p.Party.Kind, p.PaymentDate, p.Method, Status = "Completed", p.Amount };
    public async Task<Payment> CreatePayment(PaymentRequest r)
    {
        if (r.PaymentDate == default || r.PaymentDate > DateOnly.FromDateTime(DateTime.UtcNow)) throw new BusinessException("Payment date must be valid and not in the future.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var party = await GetParty(r.PartyType, r.PartyId);
        BusinessRules.CheckPayment(await Balance(party.Id), r.Amount);
        var p = new Payment { Party = party, Amount = r.Amount, PaymentDate = r.PaymentDate, Method = r.Method, Reference = $"PAY-{Guid.NewGuid():N}" };
        db.Payments.Add(p); Audit("Recorded", "Payment", p.Id); await db.SaveChangesAsync(); await tx.CommitAsync(); return p;
    }
    public async Task<PageResult<LedgerEntry>> Ledger(string kind, Guid id, ListQuery q)
    {
        var party = await GetParty(kind, id);
        var entries = db.Documents.Where(x => x.PartyId == id).Select(x => new { x.Id, x.Date, Description = x.Kind, Reference = x.Number, Debit = x.Total, Credit = 0m })
         .Concat(db.Payments.Where(x => x.PartyId == id).Select(x => new { x.Id, Date = x.PaymentDate, Description = "Payment", x.Reference, Debit = 0m, Credit = x.Amount }));
        // Opening balance has an explicit entry and sorting is deterministic.
        var opening = new LedgerEntry(party.Id, DateOnly.MinValue, "Opening balance", "OPENING", party.OpeningBalance, 0, party.OpeningBalance);
        var total = await entries.CountAsync() + 1;
        var skip = checked((q.Page - 1) * q.PageSize);
        var ordered = entries.OrderBy(x => x.Date).ThenBy(x => x.Reference);
        var beforeCount = Math.Max(0, skip - 1);
        var prior = await ordered.Take(beforeCount).SumAsync(x => (decimal?)(x.Debit - x.Credit)) ?? 0;
        var balance = party.OpeningBalance + prior;
        var result = new List<LedgerEntry>();
        if (skip == 0) result.Add(opening);
        var rows = await ordered.Skip(beforeCount).Take(q.PageSize - result.Count).ToListAsync();
        foreach (var e in rows) { balance += e.Debit - e.Credit; result.Add(new(e.Id, e.Date, e.Description, e.Reference, e.Debit, e.Credit, balance)); }
        return new(result, total, q.Page, q.PageSize);
    }
    public static async Task<PageResult<T>> Page<T>(IQueryable<T> query, ListQuery q)
    {
        var count = await query.CountAsync(); var rows = await query.Skip(checked((q.Page - 1) * q.PageSize)).Take(q.PageSize).ToListAsync();
        return new(rows, count, q.Page, q.PageSize);
    }
}
