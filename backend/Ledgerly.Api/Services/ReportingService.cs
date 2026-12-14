using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

public class ReportingService(LedgerlyDbContext db, WorkspaceService workspace)
{
    public async Task<List<ReportRow>> Reports(string type, ListQuery q)
    {
        if (type == "outstanding")
        {
            var rows = await db.Parties.Select(p => new
            {
                p.Id,
                p.Name,
                p.Kind,
                p.LastActivityAt,
                Balance = p.OpeningBalance + (db.Documents.Where(x => x.PartyId == p.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Total) ?? 0) - (db.Payments.Where(x => x.PartyId == p.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)
            }).Where(x => x.Balance > 0).OrderByDescending(x => x.Balance).ThenBy(x => x.Id).Take(100).ToListAsync();
            return rows.Select(x => new ReportRow(x.Id, x.Name, x.Kind == "Customer" ? "Customer receivable" : "Vendor payable", x.LastActivityAt, "Outstanding", x.Balance)).ToList();
        }
        var query = db.Documents.Include(x => x.Party).Where(x => x.DeletedAt == null && x.Kind == (type == "sales" ? "Sale" : "Purchase"));
        if (q.From is not null) query = query.Where(x => x.Date >= q.From);
        if (q.To is not null) query = query.Where(x => x.Date <= q.To);
        var docs = await query.OrderByDescending(x => x.Date).ThenBy(x => x.Number).Take(100).ToListAsync();
        var result = new List<ReportRow>();
        foreach (var d in docs) result.Add(new(d.Id, d.Number, d.Party?.Name ?? "Walk-in customer", d.Date, d.Kind == "Sale" ? await workspace.SaleStatus(d) : d.Status, d.Total));
        return result;
    }
    public async Task<object> Dashboard()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var month = new DateOnly(today.Year, today.Month, 1); var prev = month.AddMonths(-1);
        var sales = db.Documents.Where(x => x.Kind == "Sale" && x.DeletedAt == null);
        var current = await sales.Where(x => x.Date >= month && x.Date <= today).SumAsync(x => (decimal?)x.Total) ?? 0;
        var previous = await sales.Where(x => x.Date >= prev && x.Date < month).SumAsync(x => (decimal?)x.Total) ?? 0;
        var balances = await db.Parties.GroupBy(p => p.Kind).Select(g => new { Kind = g.Key, Balance = g.Sum(p => p.OpeningBalance + (db.Documents.Where(x => x.PartyId == p.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Total) ?? 0) - (db.Payments.Where(x => x.PartyId == p.Id && x.DeletedAt == null).Sum(x => (decimal?)x.Amount) ?? 0)) }).ToListAsync();
        var overdue = await sales.Where(x => x.DueDate < today &&
         (db.Payments.Where(p => p.PartyId == x.PartyId && p.DeletedAt == null).Sum(p => (decimal?)p.Amount) ?? 0) < (x.Party != null ? x.Party.OpeningBalance : 0) + (db.Documents.Where(d => d.Kind == "Sale" && d.DeletedAt == null && d.PartyId == x.PartyId && (d.Date < x.Date || (d.Date == x.Date && d.Number.CompareTo(x.Number) <= 0))).Sum(d => (decimal?)d.Total) ?? 0)).CountAsync();
        var weekStart = today.AddDays(-6);
        var week = await sales.Where(x => x.Date >= weekStart && x.Date <= today).GroupBy(x => x.Date).Select(g => new { Date = g.Key, Amount = g.Sum(x => x.Total) }).ToListAsync();
        var amounts = Enumerable.Range(0, 7).Select(i => week.SingleOrDefault(x => x.Date == weekStart.AddDays(i))?.Amount ?? 0).ToArray();
        var max = amounts.Max();
        var docs = await db.Documents.Include(x => x.Party).Where(x => x.DeletedAt == null).OrderByDescending(x => x.Date).ThenBy(x => x.Id).Take(6).ToListAsync();
        var payments = await db.Payments.Include(x => x.Party).Where(x => x.DeletedAt == null).OrderByDescending(x => x.PaymentDate).ThenBy(x => x.Id).Take(6).ToListAsync();
        var activity = new List<Activity>();
        foreach (var d in docs) activity.Add(new(d.Id, d.Number, d.Party?.Name ?? "Walk-in customer", d.Kind, d.Date, d.Kind == "Sale" ? await workspace.SaleStatus(d) : d.Status, d.Total));
        activity.AddRange(payments.Select(p => new Activity(p.Id, p.Reference, p.Party?.Name ?? "—", "Payment", p.PaymentDate, "Completed", p.Amount)));
        return new
        {
            MonthlySales = current,
            SalesChangePercent = previous == 0 ? 0 : BusinessRules.Money((current - previous) / previous * 100),
            OutstandingReceivables = balances.SingleOrDefault(x => x.Kind == "Customer")?.Balance ?? 0,
            VendorPayables = balances.SingleOrDefault(x => x.Kind == "Vendor")?.Balance ?? 0,
            OverdueInvoices = overdue,
            LowStockCount = await db.Products.CountAsync(x => x.StockQuantity <= x.ReorderLevel),
            WeeklySales = amounts.Select(x => max == 0 ? 0 : BusinessRules.Money(x / max * 100)),
            WeeklySalesAmount = amounts,
            RecentActivity = activity.OrderByDescending(x => x.Date).ThenBy(x => x.Id).Take(6)
        };
    }
    record Activity(Guid Id, string Reference, string Party, string Kind, DateOnly Date, string Status, decimal Amount);
}
