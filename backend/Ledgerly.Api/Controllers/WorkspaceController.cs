using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Controllers;

[ApiController]
public class WorkspaceController(LedgerlyDbContext db, ReportingService reporting, WorkspaceService workspace) : ControllerBase
{
    [HttpGet("api/dashboard/summary")] public Task<object> Dashboard() => reporting.Dashboard();
    [HttpGet("api/reports/{type:regex(^(sales|purchases|outstanding)$)}")]
    public Task<List<ReportRow>> Reports(string type, [FromQuery] ListQuery q) => reporting.Reports(type, q);
    [HttpGet("api/reports/transactions")]
    public Task<TransactionReport> Transactions([FromQuery, RegularExpression("sales|purchases|all")] string? type, [FromQuery] DateOnly from, [FromQuery] DateOnly to)
        => reporting.Transactions(type ?? "all", from, to);
    [HttpGet("api/settings")]
    public async Task<object> Settings()
    {
        var settings = await db.Settings.SingleOrDefaultAsync();
        if (settings == null)
        {
            await db.Settings.AddAsync(new Domain.BusinessSettings());
            await db.SaveChangesAsync();
            settings = await db.Settings.SingleAsync();
        }
        return new { settings.BusinessName, settings.Currency, settings.Timezone };
    }
    [HttpPut("api/settings")]
    public async Task<object> SaveSettings(SettingsRequest r)
    {
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(r.Timezone); } catch (TimeZoneNotFoundException) { throw new BusinessException("Timezone is not recognized."); }
        var s = await db.Settings.SingleAsync(); s.BusinessName = r.BusinessName.Trim(); s.Currency = r.Currency; s.Timezone = r.Timezone;
        workspace.Audit("Updated", "Settings", Guid.Empty); await db.SaveChangesAsync(); return new { s.BusinessName, s.Currency, s.Timezone };
    }
    Guid OwnerId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet("api/users/me")]
    public async Task<object> Me()
    {
        var o = await db.Owners.SingleAsync(x => x.Id == OwnerId); return new { o.Id, o.DisplayName, o.Email, o.Username, o.Role };
    }
    [HttpPut("api/users/me")]
    public async Task<object> SaveMe(ProfileRequest r)
    {
        var o = await db.Owners.SingleAsync(x => x.Id == OwnerId); o.DisplayName = r.DisplayName.Trim(); o.Email = r.Email.Trim().ToLowerInvariant();
        workspace.Audit("Updated", "Owner", o.Id); await db.SaveChangesAsync(); return new { o.Id, o.DisplayName, o.Email, o.Username, o.Role };
    }
    [HttpGet("api/audit-logs")]
    public async Task<object> Audit([FromQuery] ListQuery q)
    {
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrEmpty(q.Search)) query = query.Where(x => x.Action.Contains(q.Search) || x.Entity.Contains(q.Search));
        return await WorkspaceService.Page(query.OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id), q);
    }
}
public record ProfileRequest([Required, StringLength(200)] string DisplayName, [Required, EmailAddress, StringLength(200)] string Email);
