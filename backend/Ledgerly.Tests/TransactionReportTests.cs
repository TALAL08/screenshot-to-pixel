using Ledgerly.Api.Contracts;
using Ledgerly.Api.Services;
using Xunit;
namespace Ledgerly.Tests;

public class TransactionReportTests
{
    static TransactionReportRow Row(string kind, decimal net, decimal paid) =>
        new(Guid.NewGuid(), kind, "X", new DateOnly(2026, 1, 1), "P", net, 0, net, paid, net - paid, "Unpaid");

    [Fact]
    public void SummarySplitsSalesAndPurchasesAndNetsThem()
    {
        var s = ReportingService.Summarize([Row("Sale", 100m, 40m), Row("Sale", 50.5m, 50.5m), Row("Purchase", 70m, 0m)]);
        Assert.Equal(new TransactionTotals(2, 150.5m, 90.5m, 60m), s.Sales);
        Assert.Equal(new TransactionTotals(1, 70m, 0m, 70m), s.Purchases);
        Assert.Equal(80.5m, s.Difference);
    }

    [Fact]
    public void EmptyPeriodHasZeroTotals()
    {
        var s = ReportingService.Summarize([]);
        Assert.Equal(new TransactionTotals(0, 0, 0, 0), s.Sales);
        Assert.Equal(0m, s.Difference);
    }
}
