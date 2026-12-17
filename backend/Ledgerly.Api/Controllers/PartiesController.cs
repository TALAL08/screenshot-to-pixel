using Ledgerly.Api.Contracts;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;

[ApiController]
public abstract class PartiesController(WorkspaceService service) : ControllerBase
{
    protected abstract string Module { get; }
    string Kind => Module == "customers" ? "Customer" : "Vendor";
    [HttpGet]
    public async Task<object> List([FromQuery] ListQuery q)
    {
        var query = service.Parties(Kind).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(x => x.Name.Contains(q.Search) || (x.Company != null && x.Company.Contains(q.Search)));
        if (!string.IsNullOrEmpty(q.Status)) query = query.Where(x => x.Status == q.Status);
        var ordered = q.SortOrder == "desc" ? query.OrderByDescending(x => x.Name).ThenBy(x => x.Id) : query.OrderBy(x => x.Name).ThenBy(x => x.Id);
        var page = await WorkspaceService.Page(ordered, q); var rows = new List<object>();
        foreach (var p in page.Items) rows.Add(await service.PartyDto(p));
        return new PageResult<object>(rows, page.Total, page.Page, page.PageSize);
    }
    [HttpGet("{id:guid}")] public async Task<object> Get(Guid id) => await service.PartyDto(await service.GetParty(Kind, id));
    [HttpGet("{id:guid}/ledger")] public Task<PageResult<LedgerEntry>> Ledger(Guid id, [FromQuery] ListQuery q) => service.Ledger(Kind, id, q);
    [HttpGet("{id:guid}/statement")] public async Task<object> Statement(Guid id, [FromQuery] DateOnly from, [FromQuery] DateOnly to) => await service.CustomerStatement(Kind, id, from, to);
    [HttpPost] public async Task<IActionResult> Create(PartyRequest r) { var p = await service.SaveParty(Kind, null, r); return Created($"/api/{Module}/{p.Id}", await service.PartyDto(p)); }
    [HttpPut("{id:guid}")] public async Task<object> Update(Guid id, PartyRequest r) => await service.PartyDto(await service.SaveParty(Kind, id, r));
    [HttpDelete("{id:guid}")] public async Task<IActionResult> Delete(Guid id) { await service.DeleteParty(Kind, id); return NoContent(); }
}

[Route("api/customers")]
public class CustomersController(WorkspaceService service) : PartiesController(service) { protected override string Module => "customers"; }
[Route("api/vendors")]
public class VendorsController(WorkspaceService service) : PartiesController(service) { protected override string Module => "vendors"; }
