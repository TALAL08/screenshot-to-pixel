using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
using System.Text;
var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var key = config["Jwt:Key"];
if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32) throw new InvalidOperationException("Set Jwt__Key to a random secret of at least 32 bytes.");
var connection = config.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection.");
builder.Services.AddDbContext<LedgerlyDbContext>(o => o.UseNpgsql(connection));
builder.Services.AddScoped<AuthService>(); builder.Services.AddScoped<DocumentsService>(); builder.Services.AddScoped<WorkspaceService>(); builder.Services.AddScoped<ReportingService>(); builder.Services.AddScoped<PaymentAllocator>(); builder.Services.AddScoped<UsersService>();
builder.Services.AddControllers(); builder.Services.AddProblemDetails();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        ValidIssuer = config["Jwt:Issuer"],
        ValidAudience = config["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
var origins = config.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer(); builder.Services.AddSwaggerGen(o =>
{
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
    o.AddSecurityRequirement(document => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
});
var app = builder.Build();
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception ex)
    {
        if (ctx.Response.HasStarted) throw;
        // EF wraps serialization failures (concurrent writes) in an InvalidOperationException; unwrap so
        // they surface as the documented 409 "refresh and retry" rather than a 500.
        if (ex is InvalidOperationException { InnerException: DbUpdateException or PostgresException } wrapped) ex = wrapped.InnerException!;
        var status = ex is BusinessException b ? b.Status : ex is DbUpdateException or PostgresException ? 409 : ex is OverflowException ? 422 : 500;
        var message = ex is BusinessException ? ex.Message : status == 409 ? "The operation conflicted with existing data or a concurrent update. Refresh and retry." : status == 422 ? "The requested quantity is too large." : "The request could not be completed.";
        if (status == 500) app.Logger.LogError(ex, "Request failed {TraceId}", ctx.TraceIdentifier);
        ctx.Response.Clear(); await Results.Problem(statusCode: status, title: message, extensions: new Dictionary<string, object?> { ["traceId"] = ctx.TraceIdentifier }).ExecuteAsync(ctx);
    }
});
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.UseCors(); app.UseAuthentication(); app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapControllers();
using var scope = app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<LedgerlyDbContext>();
if (args.Contains("--migrate") || args.Contains("--bootstrap") || args.Contains("--reallocate"))
{
    if (args.Contains("--migrate")) await db.Database.MigrateAsync();
    // Applies payments recorded before invoice allocation existed (idempotent; safe to re-run).
    if (args.Contains("--migrate") || args.Contains("--reallocate"))
        await scope.ServiceProvider.GetRequiredService<PaymentAllocator>().ReallocateAll();
    if (args.Contains("--bootstrap")) await DatabaseBootstrap.Initialize(db, config);
    return;
}

// Outside Development, bring the database schema up to date on startup. In Development,
// migrations stay explicit (dotnet run -- --migrate).
if (!app.Environment.IsDevelopment())
{
    var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
    if (pending.Count > 0)
    {
        app.Logger.LogInformation("Applying {Count} pending migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await db.Database.MigrateAsync();
        // Same follow-up as --migrate: apply payments recorded before invoice allocation existed (idempotent).
        await scope.ServiceProvider.GetRequiredService<PaymentAllocator>().ReallocateAll();
    }
}


var email = "admin@gmail.com";

var existingOwner = await db.Owners
    .FirstOrDefaultAsync(x => x.Email == email);

if (existingOwner == null)
{
    var owner = new Owner
    {
        Id = Guid.NewGuid(),
        DisplayName = "Admin",
        Email = email
    };

    var passwordHasher = new PasswordHasher<Owner>();

    owner.PasswordHash = passwordHasher.HashPassword(
        owner,
        "Dev@123"
    );

    db.Owners.Add(owner);

    await db.SaveChangesAsync();

    Console.WriteLine("Admin owner created successfully.");
}
else
{
    Console.WriteLine("Admin owner already exists.");
}


app.Run();
public partial class Program;
