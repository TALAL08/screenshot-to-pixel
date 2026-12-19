using Ledgerly.Api.Services;
using Xunit;
using static Ledgerly.Api.Services.AllocationEngine;
namespace Ledgerly.Tests;

public class AllocationEngineTests
{
    static readonly Guid Inv1 = Guid.NewGuid(), Inv2 = Guid.NewGuid(), Inv3 = Guid.NewGuid();
    static readonly Guid P1 = Guid.NewGuid(), P2 = Guid.NewGuid(), P3 = Guid.NewGuid();

    static decimal On(List<Alloc> plan, Guid? doc) => plan.Where(a => a.DocumentId == doc).Sum(a => a.Amount);
    static decimal From(List<Alloc> plan, Guid payment) => plan.Where(a => a.PaymentId == payment).Sum(a => a.Amount);

    [Fact]
    public void PaymentRecordsMoneyIsAppliedOldestInvoiceFirst()
    {
        var plan = Plan([new(Inv1, 5000), new(Inv2, 3000), new(Inv3, 4000)], [new(P1, 7000, null)], []);
        Assert.Equal(5000, On(plan, Inv1));
        Assert.Equal(2000, On(plan, Inv2));
        Assert.Equal(0, On(plan, Inv3));
    }

    [Fact]
    public void OrderPaymentIsAppliedOnlyToItsOwnInvoice()
    {
        var plan = Plan([new(Inv1, 1000), new(Inv2, 1000)], [new(P1, 400, Inv2)], []);
        Assert.Equal(0, On(plan, Inv1));
        Assert.Equal(400, On(plan, Inv2));
    }

    [Fact]
    public void BoundPaymentsTakePriorityAndFifoFillsTheRest()
    {
        var plan = Plan([new(Inv1, 1000), new(Inv2, 1000)], [new(P1, 1500, null), new(P2, 600, Inv1)], []);
        Assert.Equal(600, From(plan, P2));
        Assert.Equal(1000, On(plan, Inv1));
        Assert.Equal(1000, On(plan, Inv2));
        Assert.Equal(1400, From(plan, P1)); // 100 left as customer credit
    }

    [Fact]
    public void OpeningBalanceIsSettledBeforeInvoices()
    {
        var plan = Plan([new(null, 1000), new(Inv1, 1000)], [new(P1, 1500, null)], []);
        Assert.Equal(1000, On(plan, null));
        Assert.Equal(500, On(plan, Inv1));
    }

    [Fact]
    public void NothingIsAllocatedBeyondWhatIsOwedAndExcessIsKept()
    {
        var plan = Plan([new(Inv1, 300)], [new(P1, 1000, null)], []);
        Assert.Equal(300, On(plan, Inv1));
        Assert.Equal(300, From(plan, P1)); // the other 700 stays unallocated, not dropped
    }

    [Fact]
    public void ExistingAllocationsStayWhereTheyAre()
    {
        // P2 was applied to INV-002 earlier; a re-plan must not move it to INV-001.
        var plan = Plan([new(Inv1, 1000), new(Inv2, 1000)], [new(P1, 500, null), new(P2, 1000, null)], [new(P1, Inv1, 500), new(P2, Inv2, 1000)]);
        Assert.Equal(1000, plan.Single(a => a.PaymentId == P2 && a.DocumentId == Inv2).Amount);
        Assert.Equal(500, On(plan, Inv1));
    }

    [Fact]
    public void ShrunkInvoiceReleasesNewestPaymentsFirstAndExcessFlowsOn()
    {
        var existing = new List<Alloc> { new(P1, Inv1, 600), new(P2, Inv1, 400) };
        var plan = Plan([new(Inv1, 700), new(Inv2, 1000)], [new(P1, 600, null), new(P2, 400, null)], existing);
        Assert.Equal(600, plan.Single(a => a.PaymentId == P1 && a.DocumentId == Inv1).Amount);
        Assert.Equal(100, plan.Single(a => a.PaymentId == P2 && a.DocumentId == Inv1).Amount);
        Assert.Equal(300, plan.Single(a => a.PaymentId == P2 && a.DocumentId == Inv2).Amount);
    }

    [Fact]
    public void AllocationsToRemovedDocumentsAreDroppedAndReapplied()
    {
        var plan = Plan([new(Inv2, 1000)], [new(P1, 800, null)], [new(P1, Inv1, 800)]);
        Assert.DoesNotContain(plan, a => a.DocumentId == Inv1);
        Assert.Equal(800, On(plan, Inv2));
    }

    [Fact]
    public void BoundPaymentForMissingDocumentIsNotSpreadToOtherInvoices()
    {
        var plan = Plan([new(Inv1, 1000)], [new(P3, 200, Inv3)], []);
        Assert.Empty(plan);
    }

    [Fact]
    public void PlanIsDeterministic()
    {
        Target[] targets = [new(null, 250), new(Inv1, 1000.10m), new(Inv2, 333.33m)];
        Pay[] pays = [new(P1, 500, null), new(P2, 700.01m, null), new(P3, 100, Inv2)];
        var a = Plan(targets, pays, []);
        var b = Plan(targets, pays, []);
        Assert.Equal(a.OrderBy(x => x.PaymentId).ThenBy(x => x.DocumentId), b.OrderBy(x => x.PaymentId).ThenBy(x => x.DocumentId));
        Assert.Equal(1300.01m, a.Sum(x => x.Amount)); // 100 bound + 500 + 700.01
    }
}
