using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;

// Payment Records lists every payment: those entered here and those taken on sales and
// purchase orders or recorded on a document. Each row carries the documents it was applied to.
[ApiController, Route("api/payments")]
public class PaymentsController(LedgerlyDbContext db, WorkspaceService service) : ControllerBase
{
    [HttpGet]
    public async Task<object> List([FromQuery] ListQuery q)
    {
        var query = WorkspaceService.PaymentsWithAllocations(db).AsNoTracking();
        if (q.IncludeDeleted != true) query = query.Where(x => x.DeletedAt == null);
        if (!string.IsNullOrEmpty(q.Search)) query = query.Where(x => x.Reference.Contains(q.Search)
            || (x.Party != null && x.Party.Name.Contains(q.Search))
            || (x.SourceDocument != null && x.SourceDocument.Number.Contains(q.Search))
            || x.Allocations.Any(a => a.DeletedAt == null && a.Document != null && a.Document.Number.Contains(q.Search)));
        if (q.From is not null) query = query.Where(x => x.PaymentDate >= q.From);
        if (q.To is not null) query = query.Where(x => x.PaymentDate <= q.To);
        if (!string.IsNullOrEmpty(q.Status) && q.Status != "Completed") query = query.Where(x => false);
        var ordered = q.SortOrder == "desc"
            ? query.OrderByDescending(x => x.PaymentDate).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            : query.OrderBy(x => x.PaymentDate).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id);
        var page = await WorkspaceService.Page(ordered.AsSplitQuery(), q);
        return new PageResult<object>(page.Items.Select(WorkspaceService.PaymentDto), page.Total, q.Page, q.PageSize);
    }
    [HttpGet("{id:guid}")] public async Task<object> Get(Guid id) => WorkspaceService.PaymentDto(await service.GetPayment(id));
    [HttpPost] public async Task<IActionResult> Create(PaymentRequest r) { var p = await service.CreatePayment(r); return StatusCode(201, WorkspaceService.PaymentDto(p)); }
}
