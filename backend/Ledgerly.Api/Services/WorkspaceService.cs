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
     p.OpeningBalance
     + (db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null).Sum(x => (decimal?)x.Total) ?? 0)
     - (db.Payments.Where(x => x.PartyId == id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)
     - (db.Set<DocumentPayment>().Where(x => x.Document.PartyId == id && x.DeletedAt == null && x.Document.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)).SingleAsync();
    public void Audit(string action, string entity, Guid id) => db.AuditLogs.Add(new AuditLog { Action = action, Entity = entity, EntityId = id.ToString() });
    public async Task<object> PartyDto(Party p)
    {
        var balance = await Balance(p.Id);
        return new { p.Id, p.Name, p.Company, p.Phone, p.Status, BalanceDue = balance, LastActivityAt = p.LastActivityAt };
    }
    public static object ProductDto(Product p) => new { p.Id, p.Name, p.Sku, p.Category, p.StockQuantity, p.ReorderLevel, p.UnitPrice, Status = BusinessRules.StockStatus(p.StockQuantity, p.ReorderLevel) };
    public async Task<Party> GetParty(string kind, Guid id) => await Parties(kind).SingleOrDefaultAsync(x => x.Id == id) ?? throw new BusinessException("Party not found.", 404);
    public async Task<Product> GetProduct(Guid id) => await db.Products.SingleOrDefaultAsync(x => x.Id == id) ?? throw new BusinessException("Product not found.", 404);
    public async Task<Party> SaveParty(string kind, Guid? id, PartyRequest r)
    {
        var p = id is null ? new Party { Kind = kind, OpeningBalance = BusinessRules.Money(r.BalanceDue) } : await GetParty(kind, id.Value);
        if (id is not null && r.BalanceDue != await Balance(p.Id)) throw new BusinessException("Balance is calculated from invoices and payments; it cannot be edited.");
        p.Name = r.Name.Trim(); p.Company = string.IsNullOrWhiteSpace(r.Company) ? null : r.Company.Trim(); p.Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim(); p.Status = r.Status;
        if (id is null) { p.LastActivityAt = DateOnly.FromDateTime(DateTime.UtcNow); db.Parties.Add(p); }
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
        if (await db.Documents.AnyAsync(x => x.DeletedAt == null && x.Items.Any(i => i.ProductId == id))) throw new BusinessException("A product with active accounting history cannot be deleted.", 409);
        db.Products.Remove(p); Audit("Deleted", "Product", id); await db.SaveChangesAsync();
    }
    public async Task<Document> GetDocument(string kind, Guid id) => await db.Documents.Include(x => x.Party).Include(x => x.Items).ThenInclude(i => i.Product).Include(x => x.Payments).SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind) ?? throw new BusinessException("Document not found.", 404);
    public async Task<string> SaleStatus(Document d)
    {
        var paid = d.PaidAmount + (db.DocumentPayments.Where(x => x.DocumentId == d.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0);
        if (paid >= d.Total) return "Paid";
        if (paid > 0) return "Partially Paid";
        return d.DueDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Overdue" : "Unpaid";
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
        var entries = db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null).Select(x => new { x.Id, x.Date, Description = x.Kind, Reference = x.Number, Debit = x.Total, Credit = 0m })
         .Concat(db.Payments.Where(x => x.PartyId == id && x.DeletedAt == null).Select(x => new { x.Id, Date = x.PaymentDate, Description = "Payment", x.Reference, Debit = 0m, Credit = x.Amount }));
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
        var balance = d.PartyId is null ? 0 : await Balance(d.PartyId.Value);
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
    public async Task<object> CustomerStatement(string kind, Guid id, DateOnly from, DateOnly to)
    {
        if (from > to) throw new BusinessException("The start date cannot be after the end date.");
        var p = await GetParty(kind, id);
        var sales = db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null && x.Kind == "Sale");
        var partyPayments = db.Payments.Where(x => x.PartyId == id && x.DeletedAt == null);
        var docPayments = db.Set<DocumentPayment>().Where(x => x.DeletedAt == null && x.Document.PartyId == id && x.Document.DeletedAt == null);

        // Opening balance reuses the live balance rules, restricted to activity before the start date.
        var opening = p.OpeningBalance
         + ((await sales.Where(x => x.Date < from).SumAsync(x => (decimal?)x.Total)) ?? 0)
         - ((await partyPayments.Where(x => x.PaymentDate < from).SumAsync(x => (decimal?)x.Amount)) ?? 0)
         - ((await docPayments.Where(x => x.PaymentDate < from).SumAsync(x => (decimal?)x.Amount)) ?? 0);

        var periodSales = await sales.Where(x => x.Date >= from && x.Date <= to)
         .Select(x => new { x.Date, x.Number, Debit = x.Total, Credit = 0m }).ToListAsync();
        var periodPartyPayments = await partyPayments.Where(x => x.PaymentDate >= from && x.PaymentDate <= to)
         .Select(x => new { Date = x.PaymentDate, Reference = x.Reference, Debit = 0m, Credit = x.Amount }).ToListAsync();
        var periodDocPayments = await docPayments.Where(x => x.PaymentDate >= from && x.PaymentDate <= to)
         .Select(x => new { Date = x.PaymentDate, Reference = x.Document.Number, Debit = 0m, Credit = x.Amount }).ToListAsync();

        var merged = periodSales
         .Select(x => new { x.Date, Reference = x.Number, Description = "Sales Invoice", x.Debit, x.Credit })
         .Concat(periodPartyPayments.Select(x => new { x.Date, x.Reference, Description = "Payment Received", x.Debit, x.Credit }))
         .Concat(periodDocPayments.Select(x => new { x.Date, x.Reference, Description = "Payment Received", x.Debit, x.Credit }))
         .OrderBy(x => x.Date).ThenBy(x => x.Reference).ToList();

        var balance = opening;
        var rows = new List<object>();
        foreach (var e in merged)
        {
            balance = BusinessRules.Money(balance + e.Debit - e.Credit);
            rows.Add(new { Date = e.Date.ToString("yyyy-MM-dd"), e.Reference, e.Description, e.Debit, e.Credit, Balance = balance });
        }
        var totalDebit = merged.Sum(x => x.Debit);
        var totalCredit = merged.Sum(x => x.Credit);
        return new
        {
            Customer = new { p.Id, p.Name, p.Company, p.Phone, OpeningBalance = opening },
            From = from, To = to,
            OpeningBalance = opening, TotalDebit = totalDebit, TotalCredit = totalCredit,
            ClosingBalance = BusinessRules.Money(opening + totalDebit - totalCredit),
            Rows = rows
        };
    }
    public async Task<Document> Receive(Guid id)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await db.Documents.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id && x.Kind == "Purchase") ?? throw new BusinessException("Document not found.", 404);
        if (d.DeletedAt is not null) throw new BusinessException("A deleted purchase cannot be received.", 409);
        if (d.Status == "Received") throw new BusinessException("Purchase was already received.", 409);
        foreach (var item in d.Items) { var product = await GetProduct(item.ProductId); product.StockQuantity = checked(product.StockQuantity + item.Quantity); }
        d.Status = "Received"; Audit("Received", "Purchase", id); await db.SaveChangesAsync(); await tx.CommitAsync(); return d;
    }
    public static async Task<PageResult<T>> Page<T>(IQueryable<T> query, ListQuery q)
    {
        var count = await query.CountAsync(); var rows = await query.Skip(checked((q.Page - 1) * q.PageSize)).Take(q.PageSize).ToListAsync();
        return new(rows, count, q.Page, q.PageSize);
    }
}
