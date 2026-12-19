using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;

[ApiController]
public class DocumentsController(LedgerlyDbContext db, DocumentsService documents) : ControllerBase
{
    string Kind => Request.Path.StartsWithSegments("/api/sales") ? "Sale" : "Purchase";
    [HttpGet("api/sales"), HttpGet("api/purchases")]
    public async Task<object> List([FromQuery] ListQuery q)
    {
        var kind = Kind;
        var query = db.Documents.Include(x => x.Party).Include(x => x.Items).ThenInclude(m => m.Product)
            .Include(x => x.Allocations.Where(a => a.DeletedAt == null)).ThenInclude(a => a.Payment)
            .AsSplitQuery().Where(x => x.Kind == kind);
        if (q.IncludeDeleted != true) query = query.Where(x => x.DeletedAt == null);
        if (!string.IsNullOrEmpty(q.Search)) query = query.Where(x => x.Number.Contains(q.Search) || (x.Party != null && x.Party.Name.Contains(q.Search)) || x.Description.Contains(q.Search));
        if (q.From is not null) query = query.Where(x => x.Date >= q.From);
        if (q.To is not null) query = query.Where(x => x.Date <= q.To);
        if (!string.IsNullOrEmpty(q.Status) && q.Status != "All")
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            query = q.Status switch
            {
                "Paid" => query.Where(x => x.Allocations.Where(a => a.DeletedAt == null && a.Payment.DeletedAt == null).Sum(a => a.Amount) >= x.Total - x.Discount),
                "Unpaid" => query.Where(x => !x.Allocations.Any(a => a.DeletedAt == null && a.Payment.DeletedAt == null)),
                "Partially Paid" => query.Where(x => x.Allocations.Any(a => a.DeletedAt == null && a.Payment.DeletedAt == null) && x.Allocations.Where(a => a.DeletedAt == null && a.Payment.DeletedAt == null).Sum(a => a.Amount) < x.Total - x.Discount),
                "Overdue" => query.Where(x => x.DueDate < today && x.Allocations.Where(a => a.DeletedAt == null && a.Payment.DeletedAt == null).Sum(a => a.Amount) < x.Total - x.Discount),
                _ => query.Where(x => x.Status == q.Status)
            };
        }
        var ordered = q.SortBy == "total"
         ? (q.SortOrder == "desc" ? query.OrderByDescending(x => x.Total).ThenBy(x => x.Number) : query.OrderBy(x => x.Total).ThenBy(x => x.Number))
         : (q.SortOrder == "desc" ? query.OrderByDescending(x => x.Date).ThenBy(x => x.Number) : query.OrderBy(x => x.Date).ThenBy(x => x.Number));
        var page = await WorkspaceService.Page(ordered, q); var rows = new List<object>();
        foreach (var d in page.Items) rows.Add(documents.DocumentDto(kind, d));
        return new PageResult<object>(rows, page.Total, q.Page, q.PageSize);
    }
    [HttpGet("api/sales/{id:guid}"), HttpGet("api/purchases/{id:guid}")]
    public async Task<object> Get(Guid id) => documents.DocumentDto(Kind, await documents.LoadFullPublic(Kind, id));
    [HttpPost("api/sales"), HttpPost("api/purchases")]
    public async Task<IActionResult> Create(DocumentRequest r)
    {
        var d = await documents.Create(Kind, r);
        return Created($"/api/{(Kind == "Sale" ? "sales" : "purchases")}/{d.Id}", documents.DocumentDto(Kind, d));
    }
    [HttpPut("api/sales/{id:guid}"), HttpPut("api/purchases/{id:guid}")]
    public async Task<object> Update(Guid id, DocumentRequest r) => documents.DocumentDto(Kind, await documents.Update(Kind, id, r));
    [HttpDelete("api/sales/{id:guid}"), HttpDelete("api/purchases/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id) { await documents.SoftDelete(Kind, id); return NoContent(); }
    [HttpPost("api/sales/{id:guid}/payments"), HttpPost("api/purchases/{id:guid}/payments")]
    public async Task<object> RecordPayment(Guid id, DocumentPaymentRequest r) => documents.DocumentDto(Kind, await documents.RecordPayment(Kind, id, r));
    [HttpPost("api/purchases/{id:guid}/receive")]
    public async Task<object> Receive(Guid id) { await documents.ReceiveAsync(id); return documents.DocumentDto("Purchase", await documents.ReloadPublic("Purchase", id)); }
}
