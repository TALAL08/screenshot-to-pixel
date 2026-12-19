using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace Ledgerly.Api.Services;

public record UserDto(Guid Id, string DisplayName, string? Username, string? Email, string Role, DateTime CreatedAt);

public class UsersService(LedgerlyDbContext db, WorkspaceService workspace)
{
    public Task<List<UserDto>> List() => db.Owners.AsNoTracking()
        .OrderBy(x => x.CreatedAt).ThenBy(x => x.DisplayName)
        .Select(x => new UserDto(x.Id, x.DisplayName, x.Username, x.Email, x.Role, x.CreatedAt))
        .ToListAsync();

    // System admins can only create Admin users; the system admin account itself is provisioned by migration.
    public async Task<UserDto> CreateAdmin(CreateUserRequest r)
    {
        var username = r.Username.Trim().ToLowerInvariant();
        var email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim().ToLowerInvariant();
        if (await db.Owners.AnyAsync(x => x.Username == username || x.Email == username))
            throw new BusinessException("That username is already taken.", 409);
        if (email is not null && await db.Owners.AnyAsync(x => x.Email == email || x.Username == email))
            throw new BusinessException("That email is already used by another user.", 409);
        var user = new Owner { DisplayName = r.DisplayName.Trim(), Username = username, Email = email, Role = UserRoles.Admin };
        user.PasswordHash = new PasswordHasher<Owner>().HashPassword(user, r.Password);
        db.Owners.Add(user);
        workspace.Audit("Created", "User", user.Id);
        await db.SaveChangesAsync();
        return new UserDto(user.Id, user.DisplayName, user.Username, user.Email, user.Role, user.CreatedAt);
    }
}
