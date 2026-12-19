using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

// Keeps PaymentAllocation rows in step with a party's live payments and documents.
// Callers run it inside their own serializable transaction, after SaveChanges, so that the
// payment/document change and the resulting allocations commit or roll back together.
public class PaymentAllocator(LedgerlyDbContext db)
{
    public static decimal GrandTotal(Document d) => BusinessRules.Money(d.Total - d.Discount);

    public static bool IsBound(Payment p) => p.Source != PaymentSources.Manual && p.SourceDocumentId is not null;

    // Live allocations of live payments on a document. Needs Allocations.Payment loaded.
    public static IEnumerable<PaymentAllocation> LiveAllocations(Document d) =>
        d.Allocations.Where(a => a.DeletedAt == null && a.Payment is { DeletedAt: null });

    public static decimal AppliedTo(Document d) => BusinessRules.Money(LiveAllocations(d).Sum(a => a.Amount));

    // Re-applies every live payment of a party, or, for a walk-in sale (no party), the payments
    // recorded on that one document.
    public async Task Reallocate(Guid? partyId, Guid? walkInDocumentId = null)
    {
        decimal opening = 0;
        List<Document> docs;
        List<Payment> payments;
        if (partyId is Guid pid)
        {
            var party = await db.Parties.SingleAsync(p => p.Id == pid);
            var kind = party.Kind == "Customer" ? "Sale" : "Purchase";
            opening = party.OpeningBalance;
            docs = await db.Documents.Where(d => d.PartyId == pid && d.Kind == kind && d.DeletedAt == null)
                .OrderBy(d => d.Date).ThenBy(d => d.Number).ThenBy(d => d.Id).ToListAsync();
            payments = await db.Payments.Where(p => p.PartyId == pid && p.DeletedAt == null)
                .OrderBy(p => p.PaymentDate).ThenBy(p => p.CreatedAt).ThenBy(p => p.Reference).ToListAsync();
        }
        else if (walkInDocumentId is Guid did)
        {
            docs = await db.Documents.Where(d => d.Id == did && d.PartyId == null && d.DeletedAt == null).ToListAsync();
            payments = await db.Payments.Where(p => p.SourceDocumentId == did && p.PartyId == null && p.DeletedAt == null)
                .OrderBy(p => p.PaymentDate).ThenBy(p => p.CreatedAt).ThenBy(p => p.Reference).ToListAsync();
        }
        else return;

        var paymentIds = payments.Select(p => p.Id).ToList();
        var docIds = docs.Select(d => d.Id).ToList();
        // Everything live that touches these payments or these documents, including allocations that
        // now point at something they must not (a deleted document, another party's invoice).
        var current = await db.PaymentAllocations
            .Where(a => a.DeletedAt == null && (paymentIds.Contains(a.PaymentId) || (a.DocumentId != null && docIds.Contains(a.DocumentId.Value))))
            .ToListAsync();

        var targets = new List<AllocationEngine.Target>();
        if (partyId is not null && opening > 0) targets.Add(new(null, opening));
        targets.AddRange(docs.Select(d => new AllocationEngine.Target(d.Id, GrandTotal(d))));
        var pays = payments.Select(p => new AllocationEngine.Pay(p.Id, p.Amount, IsBound(p) ? p.SourceDocumentId : null)).ToList();
        var known = paymentIds.ToHashSet();
        var plan = AllocationEngine.Plan(targets, pays,
            current.Where(a => known.Contains(a.PaymentId)).Select(a => new AllocationEngine.Alloc(a.PaymentId, a.DocumentId, a.Amount)).ToList());

        var wanted = plan.ToDictionary(a => (a.PaymentId, a.DocumentId), a => a.Amount);
        var now = DateTime.UtcNow;
        var changed = false;
        foreach (var a in current)
        {
            if (wanted.TryGetValue((a.PaymentId, a.DocumentId), out var amount) && amount == a.Amount)
            {
                wanted.Remove((a.PaymentId, a.DocumentId));
                continue;
            }
            a.DeletedAt = now;
            changed = true;
        }
        // Release replaced rows before inserting their successors so the "one live allocation per
        // payment and document" unique index is never violated mid-save.
        if (changed) await db.SaveChangesAsync();
        foreach (var ((paymentId, documentId), amount) in wanted)
            db.PaymentAllocations.Add(new PaymentAllocation { PaymentId = paymentId, DocumentId = documentId, Amount = amount, CreatedAt = now });
        if (wanted.Count > 0) await db.SaveChangesAsync();
    }

    // Soft-deletes a payment together with its live allocations.
    public async Task Void(Payment p)
    {
        var now = DateTime.UtcNow;
        p.DeletedAt = now;
        foreach (var a in await db.PaymentAllocations.Where(a => a.PaymentId == p.Id && a.DeletedAt == null).ToListAsync())
            a.DeletedAt = now;
    }

    // One-off backfill used by `--migrate` / `--reallocate`: applies payments that predate
    // allocation tracking. Idempotent: a party that is already consistent is left unchanged.
    public async Task ReallocateAll()
    {
        var partyIds = await db.Parties.Select(p => p.Id).ToListAsync();
        foreach (var id in partyIds)
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await Reallocate(id);
            await tx.CommitAsync();
            db.ChangeTracker.Clear();
        }
        var walkIns = await db.Payments.Where(p => p.PartyId == null && p.SourceDocumentId != null && p.DeletedAt == null)
            .Select(p => p.SourceDocumentId!.Value).Distinct().ToListAsync();
        foreach (var id in walkIns)
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await Reallocate(null, id);
            await tx.CommitAsync();
            db.ChangeTracker.Clear();
        }
    }
}
