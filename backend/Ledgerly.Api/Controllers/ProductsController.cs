using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
namespace Ledgerly.Api.Controllers;

[ApiController, Route("api/products")]
public class ProductsController(LedgerlyDbContext db, WorkspaceService service) : ControllerBase
{
    [HttpGet]
    public async Task<object> List([FromQuery] ListQuery q)
    {
        var query = db.Products.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(x => x.Name.Contains(q.Search) || x.Sku.Contains(q.Search));
        if (q.Status == "Out of stock") query = query.Where(x => x.StockQuantity == 0);
        if (q.Status == "Low stock") query = query.Where(x => x.StockQuantity > 0 && x.StockQuantity <= x.ReorderLevel);
        if (q.Status == "In stock") query = query.Where(x => x.StockQuantity > x.ReorderLevel);
        var ordered = q.SortBy == "unitPrice"
         ? (q.SortOrder == "desc" ? query.OrderByDescending(x => x.UnitPrice).ThenBy(x => x.Id) : query.OrderBy(x => x.UnitPrice).ThenBy(x => x.Id))
         : (q.SortOrder == "desc" ? query.OrderByDescending(x => x.Name).ThenBy(x => x.Id) : query.OrderBy(x => x.Name).ThenBy(x => x.Id));
        var page = await WorkspaceService.Page(ordered, q);
        return new PageResult<object>(page.Items.Select(WorkspaceService.ProductDto), page.Total, q.Page, q.PageSize);
    }
    [HttpGet("{id:guid}")] public async Task<object> Get(Guid id) => WorkspaceService.ProductDto(await service.GetProduct(id));
    [HttpPost] public async Task<IActionResult> Create(ProductRequest r) { var p = await service.SaveProduct(null, r); return Created($"/api/products/{p.Id}", WorkspaceService.ProductDto(p)); }
    [HttpPut("{id:guid}")] public async Task<object> Update(Guid id, ProductRequest r) => WorkspaceService.ProductDto(await service.SaveProduct(id, r));
    [HttpDelete("{id:guid}")] public async Task<IActionResult> Delete(Guid id) { await service.DeleteProduct(id); return NoContent(); }
}
