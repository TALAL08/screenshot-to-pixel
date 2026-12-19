using Ledgerly.Api.Domain;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Data;

public class LedgerlyDbContext(DbContextOptions<LedgerlyDbContext> options) : DbContext(options)
{
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<DocumentItem> DocumentItems => Set<DocumentItem>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();
    public DbSet<BusinessSettings> Settings => Set<BusinessSettings>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>().HasIndex(x => x.Sku).IsUnique();
        b.Entity<Document>().HasIndex(x => x.Number).IsUnique();
        b.Entity<Payment>().HasIndex(x => x.Reference).IsUnique();
        b.Entity<Owner>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Owner>().HasIndex(x => x.Username).IsUnique();
        b.Entity<RefreshSession>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<RefreshSession>().HasOne<Owner>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Document>().HasOne(x => x.Party).WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Payment>().HasOne(x => x.Party).WithMany().HasForeignKey(x => x.PartyId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Payment>().HasOne(x => x.SourceDocument).WithMany().HasForeignKey(x => x.SourceDocumentId).OnDelete(DeleteBehavior.Restrict);
        // One live "amount received on the order" payment per document, so saving an order twice
        // can never create a duplicate payment.
        b.Entity<Payment>().HasIndex(x => x.SourceDocumentId).IsUnique().HasFilter("\"Source\" = 'Order' AND \"DeletedAt\" IS NULL");
        b.Entity<PaymentAllocation>().HasOne(x => x.Payment).WithMany(x => x.Allocations).HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<PaymentAllocation>().HasOne(x => x.Document).WithMany(x => x.Allocations).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
        // A payment has at most one live allocation per document.
        b.Entity<PaymentAllocation>().HasIndex(x => new { x.PaymentId, x.DocumentId }).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        b.Entity<DocumentItem>().HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Document>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.DocumentId);
        b.Entity<Party>().HasIndex(x => new { x.Kind, x.Name });
        b.Entity<Document>().HasIndex(x => new { x.Kind, x.Date });
        b.Entity<Document>().HasIndex(x => x.DeletedAt);
        b.Entity<Payment>().HasIndex(x => new { x.PartyId, x.PaymentDate });
        foreach (var e in b.Model.GetEntityTypes()) foreach (var p in e.GetProperties())
        {
            if (p.ClrType == typeof(decimal)) { p.SetPrecision(18); p.SetScale(2); }
            if (p.ClrType == typeof(string)) p.SetMaxLength(p.Name == "PasswordHash" ? 1024 : 256);
        }
    }
}
