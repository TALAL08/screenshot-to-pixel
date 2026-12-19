using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

public class WorkspaceService(LedgerlyDbContext db, PaymentAllocator allocator)
{
    public IQueryable<Party> Parties(string kind) => db.Parties.Where(x => x.Kind == kind);
    // Live balance = opening balance + grand totals (after discount) of live documents
    // − live payments. Payments include those entered on orders, on documents and on Payment
    // Records, so every rupee is counted exactly once whatever screen it came from.
    public Task<decimal> Balance(Guid id) => db.Parties.Where(p => p.Id == id).Select(p =>
     p.OpeningBalance
     + (db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null).Sum(x => (decimal?)(x.Total - x.Discount)) ?? 0)
     - (db.Payments.Where(x => x.PartyId == id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)).SingleAsync();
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
    // Payment status of a document from its live allocations.
    public async Task<string> SaleStatus(Document d)
    {
        var paid = await db.PaymentAllocations.Where(a => a.DocumentId == d.Id && a.DeletedAt == null && a.Payment.DeletedAt == null).SumAsync(a => (decimal?)a.Amount) ?? 0;
        return DocumentsService.StatusOf(d, paid);
    }
    public static IQueryable<Payment> PaymentsWithAllocations(LedgerlyDbContext db) => db.Payments
        .Include(x => x.Party).Include(x => x.SourceDocument)
        .Include(x => x.Allocations.Where(a => a.DeletedAt == null)).ThenInclude(a => a.Document);

    // Requires Party, SourceDocument and live Allocations (with Document) to be loaded.
    public static object PaymentDto(Payment p)
    {
        var allocations = p.Allocations.Where(a => a.DeletedAt == null)
            .OrderBy(a => a.Document == null ? DateOnly.MinValue : a.Document.Date).ThenBy(a => a.Document == null ? "" : a.Document.Number)
            .Select(a => new
            {
                a.DocumentId,
                DocumentNumber = a.Document?.Number ?? "Opening balance",
                DocumentDate = a.Document?.Date,
                a.Amount
            }).ToList();
        var allocated = BusinessRules.Money(allocations.Sum(a => a.Amount));
        var partyType = p.Party?.Kind ?? (p.SourceDocument?.Kind == "Purchase" ? "Vendor" : "Customer");
        return new
        {
            p.Id, p.Reference, p.PartyId, PartyName = p.Party?.Name ?? "Walk-in customer", PartyType = partyType,
            p.PaymentDate, p.Method, Status = p.DeletedAt is null ? "Completed" : "Deleted", p.Amount,
            p.Source, p.SourceDocumentId, SourceDocumentNumber = p.SourceDocument?.Number,
            AllocatedAmount = allocated, UnallocatedAmount = BusinessRules.Money(p.Amount - allocated),
            Allocations = allocations, p.DeletedAt
        };
    }

    // A payment entered on Payment Records is applied FIFO: opening balance, then the oldest
    // open documents by date and number (see AllocationEngine).
    public async Task<Payment> CreatePayment(PaymentRequest r)
    {
        if (r.PaymentDate == default || r.PaymentDate > DateOnly.FromDateTime(DateTime.UtcNow)) throw new BusinessException("Payment date must be valid and not in the future.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var party = await GetParty(r.PartyType, r.PartyId);
        BusinessRules.CheckPayment(await Balance(party.Id), r.Amount);
        var p = new Payment { Party = party, PartyId = party.Id, Amount = r.Amount, PaymentDate = r.PaymentDate, Method = r.Method, Source = PaymentSources.Manual, Reference = $"PAY-{Guid.NewGuid():N}" };
        db.Payments.Add(p); Audit("Recorded", "Payment", p.Id);
        party.LastActivityAt = r.PaymentDate > party.LastActivityAt ? r.PaymentDate : party.LastActivityAt;
        await db.SaveChangesAsync();
        await allocator.Reallocate(party.Id);
        await tx.CommitAsync();
        db.ChangeTracker.Clear();
        return await PaymentsWithAllocations(db).SingleAsync(x => x.Id == p.Id);
    }

    public async Task<Payment> GetPayment(Guid id) =>
        await PaymentsWithAllocations(db).SingleOrDefaultAsync(x => x.Id == id) ?? throw new BusinessException("Payment not found.", 404);
    public async Task<PageResult<LedgerEntry>> Ledger(string kind, Guid id, ListQuery q)
    {
        var party = await GetParty(kind, id);
        var entries = db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null).Select(x => new { x.Id, x.Date, Description = x.Kind, Reference = x.Number, Debit = x.Total - x.Discount, Credit = 0m })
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
    public async Task<object> CustomerStatement(string kind, Guid id, DateOnly from, DateOnly to)
    {
        if (from > to) throw new BusinessException("The start date cannot be after the end date.");
        var p = await GetParty(kind, id);
        var docKind = kind == "Customer" ? "Sale" : "Purchase";
        var docs = db.Documents.Where(x => x.PartyId == id && x.DeletedAt == null && x.Kind == docKind);
        var payments = db.Payments.Where(x => x.PartyId == id && x.DeletedAt == null);

        // Opening balance reuses the live balance rules, restricted to activity before the start date.
        var opening = p.OpeningBalance
         + ((await docs.Where(x => x.Date < from).SumAsync(x => (decimal?)(x.Total - x.Discount))) ?? 0)
         - ((await payments.Where(x => x.PaymentDate < from).SumAsync(x => (decimal?)x.Amount)) ?? 0);

        var periodDocs = await docs.Where(x => x.Date >= from && x.Date <= to)
         .Select(x => new { x.Date, x.Number, Debit = x.Total - x.Discount }).ToListAsync();
        var periodPayments = await payments.Where(x => x.PaymentDate >= from && x.PaymentDate <= to)
         .Select(x => new
         {
             x.PaymentDate, x.Reference, x.Amount,
             Applied = x.Allocations.Where(a => a.DeletedAt == null).OrderBy(a => a.Document == null ? DateOnly.MinValue : a.Document.Date)
                 .Select(a => a.Document == null ? "Opening balance" : a.Document.Number).ToList()
         }).ToListAsync();

        var docLabel = kind == "Customer" ? "Sales Invoice" : "Purchase Order";
        var paymentLabel = kind == "Customer" ? "Payment Received" : "Payment Made";
        var merged = periodDocs
         .Select(x => new { x.Date, Reference = x.Number, Description = docLabel, x.Debit, Credit = 0m })
         .Concat(periodPayments.Select(x => new { Date = x.PaymentDate, x.Reference, Description = PaymentDescription(paymentLabel, x.Applied), Debit = 0m, Credit = x.Amount }))
         .OrderBy(x => x.Date).ThenBy(x => x.Debit > 0 ? 0 : 1).ThenBy(x => x.Reference).ToList();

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

    // "Payment Received · INV-001, INV-002" (or "· unapplied credit") so the statement shows
    // which invoices each payment settled.
    static string PaymentDescription(string label, List<string> applied)
    {
        if (applied.Count == 0) return $"{label} · unapplied credit";
        var shown = string.Join(", ", applied.Take(3));
        return applied.Count > 3 ? $"{label} · {shown} +{applied.Count - 3} more" : $"{label} · {shown}";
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
