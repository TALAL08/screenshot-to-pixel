using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

// Owns the sales/purchase document lifecycle: create, edit, soft delete, and payment
// recording. Every mutation runs in a serializable transaction and writes an audit entry.
// Money received/paid is always a Payment row (so it appears in Payment Records and the
// ledger) and is applied to documents through PaymentAllocation rows (see PaymentAllocator).
public class DocumentsService(LedgerlyDbContext db, WorkspaceService workspace, PaymentAllocator allocator)
{
    async Task<Party?> RequireParty(Guid? id, string kind)
    {
        if (id is null)
        {
            if (kind != "Customer") throw new BusinessException("A vendor is required.");
            return null;
        }
        var party = await workspace.GetParty(kind, id.Value);
        if (party.Status != "Active") throw new BusinessException($"{kind} must be active.");
        return party;
    }

    static string PartyKindOf(string kind) => kind == "Sale" ? "Customer" : "Vendor";

    async Task<Document> LoadFull(Guid id, string kind) =>
        await db.Documents.Include(x => x.Party).Include(x => x.Items).ThenInclude(i => i.Product)
            .Include(x => x.Allocations.Where(a => a.DeletedAt == null)).ThenInclude(a => a.Payment)
            .SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind)
        ?? throw new BusinessException("Document not found.", 404);

    // Live payments bound to a document (its order payment and payments recorded on it).
    Task<List<Payment>> BoundPayments(Guid documentId) =>
        db.Payments.Where(p => p.SourceDocumentId == documentId && p.DeletedAt == null && p.Source != PaymentSources.Manual)
            .OrderBy(p => p.PaymentDate).ThenBy(p => p.CreatedAt).ToListAsync();

    static Payment NewPayment(Party? party, Document d, string source, DateOnly date, string method, decimal amount) => new()
    {
        Party = party,
        PartyId = party?.Id,
        SourceDocument = d,
        SourceDocumentId = d.Id,
        Source = source,
        PaymentDate = date,
        Method = method,
        Amount = amount,
        Reference = $"PAY-{Guid.NewGuid():N}"
    };

    static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    // An order payment is dated with the order, but never in the future.
    static DateOnly ReceiptDate(DateOnly documentDate) => documentDate > Today ? Today : documentDate;

    async Task Reallocate(Guid? partyId, Guid documentId)
    {
        if (partyId is null) await allocator.Reallocate(null, documentId);
        else await allocator.Reallocate(partyId);
    }

    decimal ApplyItems(string kind, Document d, List<DocumentItemRequest> items, Dictionary<Guid, Product> products)
    {
        decimal total = 0;
        foreach (var item in items)
        {
            if (item.ProductId is null) throw new BusinessException("Every product line needs a product.");
            var product = products[item.ProductId.Value];
            var price = BusinessRules.Money(item.UnitPrice);
            if (price <= 0) throw new BusinessException("Item prices must be positive.");
            total += BusinessRules.Money(item.Quantity * price);
            if (kind == "Sale")
            {
                BusinessRules.CheckStock(product.StockQuantity, item.Quantity);
                product.StockQuantity -= item.Quantity;
            }
            var line = new DocumentItem { DocumentId = d.Id, Product = product, ProductId = product.Id, Quantity = item.Quantity, WeightKg = item.WeightKg ?? 0, UnitPrice = price };
            d.Items.Add(line);
            // Added explicitly: a new child with a pre-set Guid key that EF only discovers through the
            // navigation of an already-tracked document would be treated as an existing row (UPDATE
            // of 0 rows → concurrency error) when a document is edited.
            if (db.Entry(d).State != EntityState.Detached) db.DocumentItems.Add(line);
        }
        return total;
    }

    async Task<Dictionary<Guid, Product>> LoadProducts(IEnumerable<DocumentItemRequest> items)
    {
        var result = new Dictionary<Guid, Product>();
        foreach (var id in items.Where(i => i.ProductId is not null).Select(i => i.ProductId!.Value).Distinct())
            result[id] = await workspace.GetProduct(id);
        return result;
    }

    static void CheckLines(string kind, List<DocumentItemRequest> items, bool descriptionSale)
    {
        if (!descriptionSale && items.Count == 0) throw new BusinessException("Add at least one product line" + (kind == "Sale" ? ", or provide a description with a total." : "."));
        if (items.Count > 500 || items.Select(x => x.ProductId).Distinct().Count() != items.Count)
            throw new BusinessException("Supply 1–500 distinct products.");
    }

    static decimal FinalTotal(bool descriptionSale, decimal itemsTotal, decimal requestedTotal, decimal discount)
    {
        var total = itemsTotal;
        // Description-only sales carry the amount in Total with no item lines.
        if (descriptionSale)
        {
            total = BusinessRules.Money(requestedTotal);
            if (total <= 0) throw new BusinessException("A description-only sale needs an amount greater than zero.");
        }
        if (discount < 0) throw new BusinessException("Discount cannot be negative.");
        if (total > 0 && discount >= total) throw new BusinessException("Discount must be less than the item total.");
        return total;
    }

    public async Task<Document> Create(string kind, DocumentRequest r)
    {
        var items = r.Items ?? [];
        var descriptionSale = kind == "Sale" && items.Count == 0 && !string.IsNullOrWhiteSpace(r.Description);
        CheckLines(kind, items, descriptionSale);
        if (r.PartyId is null && kind == "Purchase") throw new BusinessException("A vendor is required.");
        if (r.PartyId is null && (!descriptionSale || r.PaidAmount > 0)) throw new BusinessException("A customer is required unless this is a fully unpaid walk-in sale.");

        var date = r.IssueDate == default ? Today : r.IssueDate;
        if (r.DueDate < date) throw new BusinessException("The due date cannot precede the document date.");
        var discount = BusinessRules.Money(r.Discount);
        var paid = BusinessRules.Money(r.PaidAmount);
        if (paid < 0) throw new BusinessException("The amount paid cannot be negative.");

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var party = await RequireParty(r.PartyId, PartyKindOf(kind));
        var d = new Document
        {
            Kind = kind,
            Number = $"{(kind == "Sale" ? "INV" : "PO")}-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            Party = party,
            PartyId = party?.Id,
            Date = date,
            DueDate = r.DueDate ?? date.AddDays(7),
            Description = (r.Description ?? "").Trim(),
            Discount = discount,
            PaymentMethod = r.PaymentMethod,
            WeightNote = (r.WeightNote ?? "").Trim(),
            Status = kind == "Sale" ? "Pending" : "Ordered"
        };
        var itemsTotal = ApplyItems(kind, d, items, await LoadProducts(items));
        d.Total = FinalTotal(descriptionSale, itemsTotal, r.TotalAmount, discount);
        if (paid > PaymentAllocator.GrandTotal(d)) throw new BusinessException("The amount paid cannot exceed the grand total.");

        if (party is not null) party.LastActivityAt = date > party.LastActivityAt ? date : party.LastActivityAt;
        db.Documents.Add(d);
        workspace.Audit("Created", kind, d.Id);
        if (paid > 0)
        {
            var payment = NewPayment(party, d, PaymentSources.Order, ReceiptDate(date), r.PaymentMethod, paid);
            db.Payments.Add(payment);
            workspace.Audit("Recorded", "Payment", payment.Id);
        }
        await db.SaveChangesAsync();
        await Reallocate(d.PartyId, d.Id);
        await tx.CommitAsync();
        return await Reload(kind, d.Id);
    }

    public async Task<Document> Update(string kind, Guid id, DocumentRequest r)
    {
        var items = r.Items ?? [];
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, kind);
        if (d.DeletedAt is not null) throw new BusinessException("A deleted document cannot be edited.", 409);
        if (r.PartyId is null && kind == "Purchase") throw new BusinessException("A vendor is required.");
        var oldPartyId = d.PartyId;

        // Stock is rolled back to the saved snapshot and re-applied from the edited lines.
        if (kind == "Sale")
            foreach (var old in d.Items) old.Product.StockQuantity += old.Quantity;
        d.Items.Clear();

        var party = await RequireParty(r.PartyId, PartyKindOf(kind));
        if (party is not null) { d.Party = party; d.PartyId = party.Id; }
        d.Date = r.IssueDate == default ? d.Date : r.IssueDate;
        if (r.DueDate < d.Date) throw new BusinessException("The due date cannot precede the document date.");
        d.DueDate = r.DueDate ?? d.DueDate;
        d.Description = (r.Description ?? "").Trim();
        d.Discount = BusinessRules.Money(r.Discount);
        d.PaymentMethod = r.PaymentMethod;
        d.WeightNote = (r.WeightNote ?? "").Trim();

        var descriptionSale = kind == "Sale" && items.Count == 0 && !string.IsNullOrWhiteSpace(d.Description);
        CheckLines(kind, items, descriptionSale);
        var itemsTotal = ApplyItems(kind, d, items, await LoadProducts(items));
        d.Total = FinalTotal(descriptionSale, itemsTotal, r.TotalAmount, d.Discount);
        d.PaidAmount = 0;
        var grand = PaymentAllocator.GrandTotal(d);

        // "Amount received" on the form is this order's own payment, not every payment on the invoice.
        var bound = await BoundPayments(d.Id);
        var orderPayment = bound.FirstOrDefault(p => p.Source == PaymentSources.Order);
        var recordedOnInvoice = BusinessRules.Money(bound.Where(p => p.Source != PaymentSources.Order).Sum(p => p.Amount));
        var newPaid = BusinessRules.Money(r.PaidAmount);
        var currentPaid = orderPayment?.Amount ?? 0;
        if (newPaid < 0) throw new BusinessException("The amount paid cannot be negative.");
        if (newPaid > 0 && d.PartyId is null) throw new BusinessException("Select a customer to record an amount received.");
        if (newPaid + recordedOnInvoice > grand)
            throw new BusinessException(recordedOnInvoice > 0
                ? $"The amount paid plus {recordedOnInvoice:0.00} already recorded on this document cannot exceed the grand total of {grand:0.00}."
                : "The amount paid cannot exceed the grand total.");
        if (newPaid > currentPaid)
        {
            // Raising the amount must not push out money that other payments already applied here.
            var outstanding = Math.Max(0, grand - PaymentAllocator.AppliedTo(d));
            if (newPaid - currentPaid > outstanding)
                throw new BusinessException($"Only {outstanding:0.00} is outstanding on this document after other payments, so the amount paid can be at most {currentPaid + outstanding:0.00}.");
        }

        if (orderPayment is not null && newPaid == 0)
        {
            await allocator.Void(orderPayment);
            workspace.Audit("Deleted", "Payment", orderPayment.Id);
        }
        else if (orderPayment is not null)
        {
            if (orderPayment.Amount != newPaid || orderPayment.Method != r.PaymentMethod || orderPayment.PaymentDate != ReceiptDate(d.Date))
                workspace.Audit("Updated", "Payment", orderPayment.Id);
            orderPayment.Amount = newPaid;
            orderPayment.Method = r.PaymentMethod;
            orderPayment.PaymentDate = ReceiptDate(d.Date);
        }
        else if (newPaid > 0)
        {
            var payment = NewPayment(d.Party, d, PaymentSources.Order, ReceiptDate(d.Date), r.PaymentMethod, newPaid);
            db.Payments.Add(payment);
            workspace.Audit("Recorded", "Payment", payment.Id);
        }

        // If the document moved to another customer/vendor, its own payments move with it.
        if (d.PartyId != oldPartyId)
            foreach (var p in bound.Where(p => p.DeletedAt == null)) { p.Party = d.Party; p.PartyId = d.PartyId; }

        if (d.Party is not null) d.Party.LastActivityAt = d.Date > d.Party.LastActivityAt ? d.Date : d.Party.LastActivityAt;
        workspace.Audit("Updated", kind, d.Id);
        await db.SaveChangesAsync();
        if (oldPartyId is not null && oldPartyId != d.PartyId) await allocator.Reallocate(oldPartyId);
        await Reallocate(d.PartyId, d.Id);
        await tx.CommitAsync();
        return await Reload(kind, d.Id);
    }

    // Deleting a document follows the soft-delete policy: the document and the payments that
    // were taken on it are marked deleted (kept for history), and payments from Payment Records
    // that were applied to it are released and re-applied to the party's other open documents.
    public async Task SoftDelete(string kind, Guid id)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, kind);
        if (d.DeletedAt is not null) throw new BusinessException("This document is already deleted.", 409);
        if (kind == "Sale")
            foreach (var item in d.Items) item.Product.StockQuantity += item.Quantity;
        d.DeletedAt = DateTime.UtcNow;
        foreach (var p in await BoundPayments(d.Id))
        {
            await allocator.Void(p);
            workspace.Audit("Deleted", "Payment", p.Id);
        }
        workspace.Audit("Deleted", kind, d.Id);
        await db.SaveChangesAsync();
        await Reallocate(d.PartyId, d.Id);
        await tx.CommitAsync();
    }

    public async Task<Document> RecordPayment(string kind, Guid id, DocumentPaymentRequest r)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, kind);
        if (d.DeletedAt is not null) throw new BusinessException("A deleted document cannot take payments.", 409);
        if (r.PaymentDate == default || r.PaymentDate > Today) throw new BusinessException("The payment date cannot be in the future.");
        var amount = BusinessRules.Money(r.Amount);
        if (amount <= 0 || amount != r.Amount) throw new BusinessException("Payment must be positive and use at most two decimal places.");
        var outstanding = BusinessRules.Money(PaymentAllocator.GrandTotal(d) - PaymentAllocator.AppliedTo(d));
        if (amount > outstanding) throw new BusinessException($"The most outstanding is {outstanding:0.00}.");
        var payment = NewPayment(d.Party, d, PaymentSources.Invoice, r.PaymentDate, r.Method, amount);
        db.Payments.Add(payment);
        workspace.Audit("Recorded", "Payment", payment.Id);
        workspace.Audit("Payment recorded", kind, d.Id);
        await db.SaveChangesAsync();
        await Reallocate(d.PartyId, d.Id);
        await tx.CommitAsync();
        return await Reload(kind, d.Id);
    }

    async Task<Document> Reload(string kind, Guid id)
    {
        db.ChangeTracker.Clear();
        return await LoadFull(id, kind);
    }

    public async Task<Document> LoadFullPublic(string kind, Guid id) => await LoadFull(id, kind);
    public Task<Document> ReloadPublic(string kind, Guid id) => Reload(kind, id);

    public static string StatusOf(Document d, decimal paid)
    {
        var grand = PaymentAllocator.GrandTotal(d);
        if (grand > 0 && paid >= grand) return "Paid";
        if (paid > 0) return "Partially Paid";
        return d.DueDate < Today ? "Overdue" : "Unpaid";
    }

    // Requires Allocations (with Payment) to be loaded, as LoadFull and the list query do.
    public object DocumentDto(string kind, Document d)
    {
        var live = PaymentAllocator.LiveAllocations(d).OrderBy(a => a.Payment.PaymentDate).ThenBy(a => a.Payment.CreatedAt).ToList();
        var paid = BusinessRules.Money(live.Sum(a => a.Amount));
        var grandTotal = PaymentAllocator.GrandTotal(d);
        var status = StatusOf(d, paid);
        var orderPaid = live.Where(a => a.Payment.Source == PaymentSources.Order && a.Payment.SourceDocumentId == d.Id).Sum(a => a.Amount);
        var payments = live.Select(a => new
        {
            a.PaymentId, a.Payment.Reference, a.Payment.PaymentDate, a.Payment.Method, a.Payment.Source,
            PaymentAmount = a.Payment.Amount, AppliedAmount = a.Amount
        }).ToList();
        var items = d.Items.Select(i => new DocumentItemDto(i.Id, i.ProductId, i.Product.Name, i.Quantity, i.WeightKg, i.UnitPrice, BusinessRules.Money(i.Quantity * i.UnitPrice)));
        return kind == "Sale" ? (object)new
        {
            d.Id, InvoiceNumber = d.Number, CustomerId = d.PartyId, CustomerName = d.Party?.Name ?? "Walk-in customer",
            IssueDate = d.Date, d.DueDate, d.Description, ItemCount = d.Items.Count, Status = status, d.Discount,
            GrandTotal = grandTotal, AmountPaid = paid, AmountReceivedOnOrder = orderPaid,
            Receivable = BusinessRules.Money(grandTotal - paid), d.Total,
            d.PaymentMethod, d.DeletedAt, d.WeightNote, Items = items, Payments = payments
        } : new
        {
            d.Id, PurchaseNumber = d.Number, VendorId = d.PartyId, VendorName = d.Party?.Name ?? "",
            OrderDate = d.Date, d.DueDate, d.Description, ItemCount = d.Items.Count, Status = status, d.Discount,
            GrandTotal = grandTotal, AmountPaid = paid, AmountReceivedOnOrder = orderPaid,
            Payable = BusinessRules.Money(grandTotal - paid), d.Total,
            d.PaymentMethod, d.DeletedAt, d.WeightNote, Items = items, Payments = payments
        };
    }

    public async Task<Document> ReceiveAsync(Guid id)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var d = await LoadFull(id, "Purchase");
        if (d.DeletedAt is not null) throw new BusinessException("A deleted purchase cannot be received.", 409);
        if (d.Status == "Received") throw new BusinessException("Purchase was already received.", 409);
        foreach (var item in d.Items) item.Product.StockQuantity = checked(item.Product.StockQuantity + item.Quantity);
        d.Status = "Received"; workspace.Audit("Received", "Purchase", d.Id); await db.SaveChangesAsync(); await tx.CommitAsync(); return d;
    }
}
