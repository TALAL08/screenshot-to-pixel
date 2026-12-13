using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;

[ApiController]
public class DocumentsController(LedgerlyDbContext db, WorkspaceService service) : ControllerBase
{
    string Kind => Request.Path.StartsWithSegments("/api/sales") ? "Sale" : "Purchase";
    [HttpGet("api/sales"), HttpGet("api/purchases")]
    public async Task<object> List([FromQuery] ListQuery q)
    {
        var kind = Kind;
        var query = db.Documents.Include(x => x.Party).Include(x => x.Items).Where(x => x.Kind == kind);
        if (!string.IsNullOrEmpty(q.Search)) query = query.Where(x => x.Number.Contains(q.Search) || x.Party.Name.Contains(q.Search));
        if (q.From is not null) query = query.Where(x => x.Date >= q.From);
        if (q.To is not null) query = query.Where(x => x.Date <= q.To);
        if (!string.IsNullOrEmpty(q.Status))
        {
            if (kind == "Purchase")
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                query = q.Status == "Overdue" ? query.Where(x => x.Status == "Ordered" && x.DueDate < today)
                 : q.Status == "Ordered" ? query.Where(x => x.Status == "Ordered" && x.DueDate >= today) : query.Where(x => x.Status == q.Status);
            }
            else
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                query = query.Where(x => q.Status == "Paid"
                 ? (db.Payments.Where(p => p.PartyId == x.PartyId).Sum(p => (decimal?)p.Amount) ?? 0) >= x.Party.OpeningBalance + (db.Documents.Where(d => d.Kind == "Sale" && d.PartyId == x.PartyId && (d.Date < x.Date || (d.Date == x.Date && d.Number.CompareTo(x.Number) <= 0))).Sum(d => (decimal?)d.Total) ?? 0)
                 : (q.Status == "Overdue" ? x.DueDate < today : q.Status == "Pending" && x.DueDate >= today) && (db.Payments.Where(p => p.PartyId == x.PartyId).Sum(p => (decimal?)p.Amount) ?? 0) < x.Party.OpeningBalance + (db.Documents.Where(d => d.Kind == "Sale" && d.PartyId == x.PartyId && (d.Date < x.Date || (d.Date == x.Date && d.Number.CompareTo(x.Number) <= 0))).Sum(d => (decimal?)d.Total) ?? 0));
            }
        }
        var ordered = q.SortBy == "total"
         ? (q.SortOrder == "desc" ? query.OrderByDescending(x => x.Total).ThenBy(x => x.Number) : query.OrderBy(x => x.Total).ThenBy(x => x.Number))
         : (q.SortOrder == "desc" ? query.OrderByDescending(x => x.Date).ThenBy(x => x.Number) : query.OrderBy(x => x.Date).ThenBy(x => x.Number));
        var page = await WorkspaceService.Page(ordered, q); var rows = new List<object>();
        foreach (var d in page.Items) rows.Add(await service.DocumentDto(d));
        return new PageResult<object>(rows, page.Total, q.Page, q.PageSize);
    }
    [HttpGet("api/sales/{id:guid}"), HttpGet("api/purchases/{id:guid}")]
    public async Task<object> Get(Guid id) => await service.DocumentDto(await service.GetDocument(Kind, id));
    [HttpPost("api/sales")]
    public async Task<IActionResult> Sale(SaleRequest r)
    {
        var d = await service.CreateDocument("Sale", r.CustomerId, r.IssueDate, r.DueDate, r.Items.Select(x => (x.ProductId, x.Quantity, x.UnitPrice)).ToList());
        return Created($"/api/sales/{d.Id}", await service.DocumentDto(d));
    }
    [HttpPost("api/purchases")]
    public async Task<IActionResult> Purchase(PurchaseRequest r)
    {
        var d = await service.CreateDocument("Purchase", r.VendorId, r.OrderDate, r.ExpectedAt, r.Items.Select(x => (x.ProductId, x.Quantity, x.UnitCost)).ToList());
        return Created($"/api/purchases/{d.Id}", await service.DocumentDto(d));
    }
    [HttpPost("api/purchases/{id:guid}/receive")] public async Task<object> Receive(Guid id) => await service.DocumentDto(await service.Receive(id));
}
