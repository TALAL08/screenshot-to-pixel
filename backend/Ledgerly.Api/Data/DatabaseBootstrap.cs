using Ledgerly.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Data;

public static class DatabaseBootstrap
{
    public static async Task Initialize(LedgerlyDbContext db, IConfiguration config)
    {
        if (!await db.Owners.AnyAsync())
        {
            var email = config["Bootstrap:OwnerEmail"];
            var password = config["Bootstrap:OwnerPassword"];
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || password.Length < 12)
                throw new InvalidOperationException("Set Bootstrap__OwnerEmail and Bootstrap__OwnerPassword (at least 12 characters) for initial owner provisioning.");
            var owner = new Owner { Email = email.Trim().ToLowerInvariant(), DisplayName = "Business owner" };
            owner.PasswordHash = new PasswordHasher<Owner>().HashPassword(owner, password);
            db.Owners.Add(owner);
        }
        if (!await db.Settings.AnyAsync()) db.Settings.Add(new BusinessSettings());
        await db.SaveChangesAsync();
    }
}
