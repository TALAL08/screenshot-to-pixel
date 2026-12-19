namespace Ledgerly.Api.Services;

// Pure, database-free planning of how a party's payments are applied to what it owes.
// Kept separate from EF so the accounting rules can be unit tested directly.
//
// Rules, in order:
//  1. A payment bound to a document (amount received on the order, or a payment recorded on
//     that document) is applied to that document first, and only to it.
//  2. Existing allocations of unbound payments are kept where they still fit, so a payment
//     shown against INV-002 stays there; when a target owes less than is applied to it,
//     the newest payments are released first.
//  3. Whatever is still unapplied is spread first-in-first-out: oldest payment first, to the
//     opening balance, then documents ordered by date and number.
//  4. Anything left over stays unallocated (customer credit / vendor advance). Nothing is
//     dropped and no target ever receives more than it owes.
public static class AllocationEngine
{
    // DocumentId null = opening balance. Targets must be passed in FIFO order.
    public sealed record Target(Guid? DocumentId, decimal Owed);
    // Payments must be passed in FIFO order (payment date, then creation time, then reference).
    public sealed record Pay(Guid Id, decimal Amount, Guid? BoundDocumentId);
    public sealed record Alloc(Guid PaymentId, Guid? DocumentId, decimal Amount);

    public static List<Alloc> Plan(IReadOnlyList<Target> targets, IReadOnlyList<Pay> payments, IReadOnlyList<Alloc> existing)
    {
        var room = new Dictionary<TargetKey, decimal>();
        foreach (var t in targets) room[new(t.DocumentId)] = Math.Max(0, BusinessRules.Money(t.Owed));
        var left = payments.ToDictionary(p => p.Id, p => Math.Max(0, BusinessRules.Money(p.Amount)));
        var order = payments.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var planned = new Dictionary<(Guid PaymentId, TargetKey Target), decimal>();

        void Apply(Guid paymentId, TargetKey target, decimal amount)
        {
            if (amount <= 0) return;
            room[target] -= amount;
            left[paymentId] -= amount;
            planned[(paymentId, target)] = planned.GetValueOrDefault((paymentId, target)) + amount;
        }

        // 1. Bound payments go to their own document.
        foreach (var p in payments.Where(p => p.BoundDocumentId is not null))
        {
            var key = new TargetKey(p.BoundDocumentId);
            if (!room.TryGetValue(key, out var free)) continue;
            Apply(p.Id, key, Math.Min(free, left[p.Id]));
        }

        // 2. Keep existing allocations of unbound payments where they still fit; oldest payments win.
        var unbound = payments.Where(p => p.BoundDocumentId is null).Select(p => p.Id).ToHashSet();
        foreach (var a in existing
                     .Where(a => unbound.Contains(a.PaymentId) && room.ContainsKey(new(a.DocumentId)))
                     .OrderBy(a => order[a.PaymentId]))
        {
            var key = new TargetKey(a.DocumentId);
            Apply(a.PaymentId, key, Math.Min(BusinessRules.Money(a.Amount), Math.Min(room[key], left[a.PaymentId])));
        }

        // 3. FIFO for whatever is still unapplied.
        foreach (var p in payments.Where(p => p.BoundDocumentId is null))
            foreach (var t in targets)
            {
                if (left[p.Id] <= 0) break;
                var key = new TargetKey(t.DocumentId);
                Apply(p.Id, key, Math.Min(room[key], left[p.Id]));
            }

        return planned.Where(x => x.Value > 0)
            .Select(x => new Alloc(x.Key.PaymentId, x.Key.Target.DocumentId, BusinessRules.Money(x.Value)))
            .ToList();
    }

    // Wraps the nullable id so the opening balance (null) can be a dictionary key.
    readonly record struct TargetKey(Guid? DocumentId);
}
