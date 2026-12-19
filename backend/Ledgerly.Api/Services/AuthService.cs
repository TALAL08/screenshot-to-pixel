using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Ledgerly.Api.Contracts;
using Ledgerly.Api.Data;
using Ledgerly.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
namespace Ledgerly.Api.Services;

public class AuthService(LedgerlyDbContext db, IConfiguration config)
{
    public async Task<TokenResponse> Login(LoginRequest input)
    {
        var login = (input.Username ?? input.Email ?? "").Trim().ToLowerInvariant();
        if (login.Length == 0) throw new BusinessException("Invalid email or password.", 401);
        var owner = await db.Owners.SingleOrDefaultAsync(x => x.Username == login || x.Email == login);
        if (owner is null || new PasswordHasher<Owner>().VerifyHashedPassword(owner, owner.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            throw new BusinessException("Invalid email or password.", 401);
        return await Issue(owner);
    }
    public async Task<TokenResponse> Refresh(string token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var hash = Hash(token);
        var session = await db.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == hash);
        if (session is null || session.ExpiresAt <= DateTime.UtcNow) throw new BusinessException("Refresh token is invalid or expired.", 401);
        var owner = await db.Owners.SingleAsync(x => x.Id == session.OwnerId);
        db.RefreshSessions.Remove(session);
        var response = await Issue(owner);
        await tx.CommitAsync();
        return response;
    }
    public async Task Logout(string token)
    {
        var hash = Hash(token);
        await db.RefreshSessions.Where(x => x.TokenHash == hash).ExecuteDeleteAsync();
    }
    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    async Task<TokenResponse> Issue(Owner owner)
    {
        var now = DateTime.UtcNow; var expires = now.AddMinutes(15);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
        var jwt = new JwtSecurityToken(config["Jwt:Issuer"], config["Jwt:Audience"],
         [new Claim(JwtRegisteredClaimNames.Sub, owner.Id.ToString()), new Claim("name", owner.DisplayName), new Claim(ClaimTypes.Role, owner.Role), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())],
         now, expires, new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        await db.RefreshSessions.Where(x => x.ExpiresAt <= now).ExecuteDeleteAsync();
        db.RefreshSessions.Add(new RefreshSession { OwnerId = owner.Id, TokenHash = Hash(refresh), ExpiresAt = now.AddDays(7) });
        await db.SaveChangesAsync();
        return new(new JwtSecurityTokenHandler().WriteToken(jwt), refresh, expires);
    }
}
