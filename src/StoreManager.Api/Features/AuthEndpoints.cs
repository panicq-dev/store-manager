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

public static class AuthEndpoints
{
    public const int MinPasswordLength = 6;

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Autenticação");

        auth.MapGet("/status", async (AppDbContext db, CancellationToken ct) =>
        {
            var needsSetup = !await db.Users.AnyAsync(ct);
            var store = await db.StoreSettings.AsNoTracking().OrderBy(x => x.CreatedAt).Select(s => s.StoreName).FirstOrDefaultAsync(ct);
            var version = typeof(AuthEndpoints).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
            return new AuthStatusResponse(needsSetup, store ?? "Store Manager", version);
        }).AllowAnonymous();

        // Primeiro acesso: cria o administrador e a loja. Só funciona com o banco vazio.
        auth.MapPost("/setup", async (SetupRequest req, AppDbContext db, IPasswordHasher<User> hasher, TokenService tokens, CancellationToken ct) =>
        {
            if (await db.Users.AnyAsync(ct))
                throw new DomainException("O sistema já foi configurado.");
            Guard.Required(req.StoreName, "nome da loja");
            Guard.Required(req.AdminName, "nome");
            ValidateCredentials(req.Username, req.Password);

            var user = new User { Name = req.AdminName.Trim(), Username = Normalize(req.Username), Role = UserRole.Admin };
            user.PasswordHash = hasher.HashPassword(user, req.Password);
            user.LastLoginAt = DateTimeOffset.UtcNow;
            db.Users.Add(user);

            var settings = await db.StoreSettings.OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (settings is null) db.StoreSettings.Add(new StoreSettings { StoreName = req.StoreName.Trim(), PixMerchantName = req.StoreName.Trim() });
            else settings.StoreName = req.StoreName.Trim();

            await db.SaveChangesAsync(ct);
            var (token, expires) = tokens.Create(user);
            return new LoginResponse(token, expires, user.ToDto());
        }).AllowAnonymous();

        auth.MapPost("/login", async (LoginRequest req, AppDbContext db, IPasswordHasher<User> hasher, TokenService tokens, CancellationToken ct) =>
        {
            var username = Normalize(req.Username ?? string.Empty);
            var user = await db.Users.FirstOrDefaultAsync(u => u.Username == username, ct);
            if (user is null || !user.Active || string.IsNullOrEmpty(req.Password))
                return Results.Problem("Usuário ou senha inválidos.", statusCode: StatusCodes.Status401Unauthorized);

            var result = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
            if (result == PasswordVerificationResult.Failed)
                return Results.Problem("Usuário ou senha inválidos.", statusCode: StatusCodes.Status401Unauthorized);
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
                user.PasswordHash = hasher.HashPassword(user, req.Password);

            user.LastLoginAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            var (token, expires) = tokens.Create(user);
            return Results.Ok(new LoginResponse(token, expires, user.ToDto()));
        }).AllowAnonymous().RequireRateLimiting("login");

        auth.MapGet("/me", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var id = http.User.UserId();
            var user = Guard.Found(await db.Users.FindAsync([id], ct), "Usuário");
            return user.ToDto();
        }).RequireAuthorization();

        auth.MapPost("/password", async (ChangePasswordRequest req, HttpContext http, AppDbContext db, IPasswordHasher<User> hasher, CancellationToken ct) =>
        {
            var user = Guard.Found(await db.Users.FindAsync([http.User.UserId()], ct), "Usuário");
            if (string.IsNullOrEmpty(req.CurrentPassword) ||
                hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword) == PasswordVerificationResult.Failed)
                throw new DomainException("Senha atual incorreta.");
            ValidatePassword(req.NewPassword);
            user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    public static string Normalize(string username) => username.Trim().ToLowerInvariant();

    public static void ValidateCredentials(string? username, string? password)
    {
        Guard.Required(username, "usuário");
        if (username!.Trim().Length < 3 || username.Any(char.IsWhiteSpace))
            throw new DomainException("O usuário deve ter ao menos 3 caracteres e não pode ter espaços.");
        ValidatePassword(password);
    }

    public static void ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new DomainException($"A senha deve ter ao menos {MinPasswordLength} caracteres.");
    }
}
