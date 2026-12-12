using Ledgerly.Api.Contracts;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;
[ApiController, Route("api/{module:regex(^(customers|vendors)$)}")]
public class PartiesController(WorkspaceService service) : ControllerBase {
 static string Kind(string module) => module == "customers" ? "Customer" : "Vendor";
 [HttpGet] public async Task<object> List(string module, [FromQuery] ListQuery q) {
  var query = service.Parties(Kind(module)).AsNoTracking();
  if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(x => x.Name.Contains(q.Search) || x.Company.Contains(q.Search));
  if (!string.IsNullOrEmpty(q.Status)) query = query.Where(x => x.Status == q.Status);
  var ordered = q.SortOrder == "desc" ? query.OrderByDescending(x => x.Name).ThenBy(x => x.Id) : query.OrderBy(x => x.Name).ThenBy(x => x.Id);
  var page = await WorkspaceService.Page(ordered, q); var rows = new List<object>();
  foreach (var p in page.Items) rows.Add(await service.PartyDto(p));
  return new PageResult<object>(rows, page.Total, page.Page, page.PageSize);
 }
 [HttpGet("{id:guid}")] public async Task<object> Get(string module, Guid id) => await service.PartyDto(await service.GetParty(Kind(module), id));
 [HttpGet("{id:guid}/ledger")] public Task<PageResult<LedgerEntry>> Ledger(string module, Guid id, [FromQuery] ListQuery q) => service.Ledger(Kind(module), id, q);
 [HttpPost] public async Task<IActionResult> Create(string module, PartyRequest r) { var p = await service.SaveParty(Kind(module), null, r); return Created($"/api/{module}/{p.Id}", await service.PartyDto(p)); }
 [HttpPut("{id:guid}")] public async Task<object> Update(string module, Guid id, PartyRequest r) => await service.PartyDto(await service.SaveParty(Kind(module), id, r));
 [HttpDelete("{id:guid}")] public async Task<IActionResult> Delete(string module, Guid id) { await service.DeleteParty(Kind(module), id); return NoContent(); }
}
