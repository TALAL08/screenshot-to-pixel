using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;

[ApiController, Route("api/payments")]
public class PaymentsController(LedgerlyDbContext db, WorkspaceService service) : ControllerBase
{
    [HttpGet]
    public async Task<object> List([FromQuery] ListQuery q)
    {
        var query = db.Payments.Include(x => x.Party).AsQueryable();
        if (!string.IsNullOrEmpty(q.Search)) query = query.Where(x => x.Reference.Contains(q.Search) || x.Party.Name.Contains(q.Search));
        if (q.From is not null) query = query.Where(x => x.PaymentDate >= q.From);
        if (q.To is not null) query = query.Where(x => x.PaymentDate <= q.To);
        if (!string.IsNullOrEmpty(q.Status) && q.Status != "Completed") query = query.Where(x => false);
        var ordered = q.SortOrder == "desc" ? query.OrderByDescending(x => x.PaymentDate).ThenBy(x => x.Id) : query.OrderBy(x => x.PaymentDate).ThenBy(x => x.Id);
        var page = await WorkspaceService.Page(ordered, q);
        return new PageResult<object>(page.Items.Select(WorkspaceService.PaymentDto), page.Total, q.Page, q.PageSize);
    }
    [HttpPost] public async Task<IActionResult> Create(PaymentRequest r) { var p = await service.CreatePayment(r); return StatusCode(201, WorkspaceService.PaymentDto(p)); }
}
