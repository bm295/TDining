using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TDining.Api.Domain.Entities;
using TDining.Api.Infrastructure.Persistence;

namespace TDining.Api.Infrastructure.Security;

public sealed record LoginRequest(string Username, string Password);
public sealed record CreateStaffLoginRequest(string Username, string Password, StaffRole Role);

public sealed class StaffAuthentication(TDiningDbContext db, IPasswordHasher<StaffLogin> hasher)
{
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<StaffLogin>().HashPassword(null!, "NotARealAccountPassword!"));

    public async Task<StaffLogin?> AuthenticateAsync(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Length > 100 || string.IsNullOrEmpty(request.Password) || request.Password.Length > 256) return null;
        var normalized = request.Username.Trim().ToUpperInvariant();
        var login = await db.StaffLogins.SingleOrDefaultAsync(x => x.NormalizedUsername == normalized, ct);
        var result = hasher.VerifyHashedPassword(login!, login?.PasswordHash ?? DummyHash.Value, request.Password);
        if (login is null || result == PasswordVerificationResult.Failed) return null;
        return login;
    }

    public async Task<StaffLogin> CreateAsync(Guid staffId, CreateStaffLoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Trim().Length > 100) throw new InvalidOperationException("Username is required and must be at most 100 characters.");
        if (request.Password is null || request.Password.Length is < 12 or > 256) throw new InvalidOperationException("Password must be between 12 and 256 characters.");
        if (!Enum.IsDefined(request.Role)) throw new InvalidOperationException("Invalid staff role.");
        if (!await db.StaffMembers.AnyAsync(x => x.Id == staffId, ct)) throw new InvalidOperationException("Staff member not found.");
        if (await db.StaffLogins.AnyAsync(x => x.StaffMemberId == staffId, ct)) throw new InvalidOperationException("Staff member already has a login.");
        var username = request.Username.Trim();
        if (await db.StaffLogins.AnyAsync(x => x.NormalizedUsername == username.ToUpperInvariant(), ct)) throw new InvalidOperationException("Username is already in use.");
        var login = new StaffLogin(staffId, username, "", request.Role);
        login = new StaffLogin(staffId, username, hasher.HashPassword(login, request.Password), request.Role);
        db.StaffLogins.Add(login);
        await db.SaveChangesAsync(ct);
        return login;
    }

    public static ClaimsPrincipal CreatePrincipal(StaffLogin login)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, login.StaffMemberId.ToString()), new Claim(ClaimTypes.Name, login.Username), new Claim(ClaimTypes.Role, login.Role.ToString()), new Claim("session_stamp", login.SessionStamp) };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
    {
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = context.Principal?.FindFirstValue(ClaimTypes.Role);
        var db = context.HttpContext.RequestServices.GetRequiredService<TDiningDbContext>();
        var login = Guid.TryParse(id, out var staffId) ? await db.StaffLogins.AsNoTracking().SingleOrDefaultAsync(x => x.StaffMemberId == staffId, context.HttpContext.RequestAborted) : null;
        if (login is null || login.Role.ToString() != role || login.SessionStamp != context.Principal?.FindFirstValue("session_stamp"))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    public async Task InvalidateSessionsAsync(Guid staffId, CancellationToken ct)
    {
        var login = await db.StaffLogins.SingleAsync(x => x.StaffMemberId == staffId, ct);
        login.InvalidateSessions();
        await db.SaveChangesAsync(ct);
    }
}

public static class BootstrapAdmin
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration, CancellationToken ct = default)
    {
        var username = configuration["TDining:Bootstrap:Username"];
        var password = configuration["TDining:Bootstrap:Password"];
        if (string.IsNullOrEmpty(username) && string.IsNullOrEmpty(password)) return;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password)) throw new InvalidOperationException("Both bootstrap username and password are required.");
        var db = services.GetRequiredService<TDiningDbContext>();
        if (await db.StaffLogins.AnyAsync(ct)) return;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var staff = new StaffMember(Guid.NewGuid(), "Administrator");
        db.StaffMembers.Add(staff);
        await db.SaveChangesAsync(ct);
        await services.GetRequiredService<StaffAuthentication>().CreateAsync(staff.Id, new(username, password, StaffRole.Admin), ct);
        await tx.CommitAsync(ct);
    }
}
