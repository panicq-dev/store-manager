using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/users").WithTags("Usuários").RequireAuthorization(Policies.Management);

        g.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            (await db.Users.AsNoTracking().OrderBy(u => u.Name).ToListAsync(ct)).Select(u => u.ToDto()));

        g.MapPost("/", async (UserUpsertRequest req, HttpContext http, AppDbContext db, IPasswordHasher<User> hasher, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            AuthEndpoints.ValidateCredentials(req.Username, req.Password);
            EnsureCanAssign(http, req.Role);
            var username = AuthEndpoints.Normalize(req.Username);
            if (await db.Users.AnyAsync(u => u.Username == username, ct))
                throw new DomainException("Já existe um usuário com esse login.");

            var user = new User { Name = req.Name.Trim(), Username = username, Role = req.Role, Active = req.Active };
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/users/{user.Id}", user.ToDto());
        });

        g.MapPut("/{id:guid}", async (Guid id, UserUpsertRequest req, HttpContext http, AppDbContext db, IPasswordHasher<User> hasher, CancellationToken ct) =>
        {
            var user = Guard.Found(await db.Users.FindAsync([id], ct), "Usuário");
            Guard.Required(req.Name, "nome");
            EnsureCanAssign(http, req.Role);
            if (user.Role == UserRole.Admin && !http.User.IsInRole(nameof(UserRole.Admin)))
                throw new DomainException("Somente um administrador pode alterar outro administrador.");

            var username = AuthEndpoints.Normalize(req.Username);
            if (username != user.Username && await db.Users.AnyAsync(u => u.Username == username, ct))
                throw new DomainException("Já existe um usuário com esse login.");

            var removingAdmin = user.Role == UserRole.Admin && (req.Role != UserRole.Admin || !req.Active);
            if (removingAdmin && await db.Users.CountAsync(u => u.Role == UserRole.Admin && u.Active, ct) <= 1)
                throw new DomainException("É preciso manter ao menos um administrador ativo.");

            user.Name = req.Name.Trim();
            user.Username = username;
            user.Role = req.Role;
            user.Active = req.Active;
            if (!string.IsNullOrEmpty(req.Password))
            {
                AuthEndpoints.ValidatePassword(req.Password);
                user.PasswordHash = hasher.HashPassword(user, req.Password);
            }
            user.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return user.ToDto();
        });
    }

    private static void EnsureCanAssign(HttpContext http, UserRole role)
    {
        if (role == UserRole.Admin && !http.User.IsInRole(nameof(UserRole.Admin)))
            throw new DomainException("Somente um administrador pode criar administradores.");
    }
}
