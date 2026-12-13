using Ledgerly.Api.Services;
using Xunit;
namespace Ledgerly.Tests;

public class BusinessRulesTests
{
    [Fact] public void TotalsRoundEachLineToPaisa() => Assert.Equal(10.01m, BusinessRules.Total([(1, 3.335m), (2, 3.335m)]));
    [Fact] public void EmptyInvoicesAreRejected() => Assert.Throws<BusinessException>(() => BusinessRules.Total([]));
    [Fact] public void NegativeItemQuantityIsRejected() => Assert.Throws<BusinessException>(() => BusinessRules.Total([(-1, 10m)]));
    [Fact] public void ZeroItemPriceIsRejected() => Assert.Throws<BusinessException>(() => BusinessRules.Total([(1, 0m)]));
    [Fact] public void OversellingIsRejected() => Assert.Throws<BusinessException>(() => BusinessRules.CheckStock(3, 4));
    [Fact] public void ExactStockCanBeSold() => BusinessRules.CheckStock(3, 3);
    [Fact] public void OverpaymentsAreRejected() => Assert.Throws<BusinessException>(() => BusinessRules.CheckPayment(100m, 100.01m));
    [Fact] public void FullBalanceCanBePaid() => BusinessRules.CheckPayment(100m, 100m);
    [Fact] public void FractionalPaisaPaymentIsRejected() => Assert.Throws<BusinessException>(() => BusinessRules.CheckPayment(100m, 1.001m));
    [Fact] public void ZeroPaymentIsRejected() => Assert.Throws<BusinessException>(() => BusinessRules.CheckPayment(100m, 0m));
    [Theory]
    [InlineData(0, 5, "Out of stock")]
    [InlineData(5, 5, "Low stock")]
    [InlineData(6, 5, "In stock")]
    public void StockThresholdsAreDerived(int stock, int reorder, string status) => Assert.Equal(status, BusinessRules.StockStatus(stock, reorder));
}
