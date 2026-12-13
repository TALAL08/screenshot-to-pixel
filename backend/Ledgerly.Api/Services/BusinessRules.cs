namespace Ledgerly.Api.Services;

public class BusinessException(string message, int status = 422) : Exception(message) { public int Status { get; } = status; }
public static class BusinessRules
{
    public static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    public static decimal Total(IEnumerable<(int Quantity, decimal Price)> items)
    {
        var rows = items.ToList();
        if (rows.Count == 0 || rows.Any(x => x.Quantity <= 0 || x.Price <= 0)) throw new BusinessException("At least one positive item is required.");
        return rows.Sum(x => Money(x.Quantity * x.Price));
    }
    public static void CheckStock(int stock, int requested)
    {
        if (requested <= 0 || requested > stock) throw new BusinessException("Insufficient stock.");
    }
    public static void CheckPayment(decimal balance, decimal amount)
    {
        if (amount <= 0 || amount > balance || Money(amount) != amount) throw new BusinessException("Payment must be positive, use at most two decimal places, and not exceed the outstanding balance.");
    }
    public static string StockStatus(int stock, int reorder) => stock == 0 ? "Out of stock" : stock <= reorder ? "Low stock" : "In stock";
}
