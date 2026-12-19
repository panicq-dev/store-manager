using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class CustomerEndpoints
{
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/customers").WithTags("Clientes").RequireAuthorization();

        g.MapGet("/", async (string? search, bool? withBalance, AppDbContext db, CancellationToken ct) =>
        {
            var q = db.Customers.AsNoTracking().Where(c => c.Active);
            if (withBalance == true) q = q.Where(c => c.Balance > 0);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim().ToLower();
                var digits = new string(search.Where(char.IsDigit).ToArray());
                q = q.Where(c => c.Name.ToLower().Contains(s) || (digits.Length >= 4 && c.Phone != null && c.Phone.Contains(digits)));
            }
            return (await q.OrderBy(c => c.Name).Take(200).ToListAsync(ct)).Select(c => c.ToDto());
        });

        g.MapGet("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
            Guard.Found(await db.Customers.FindAsync([id], ct), "Cliente").ToDto());

        g.MapGet("/{id:guid}/orders", async (Guid id, AppDbContext db, CancellationToken ct) =>
            (await db.Orders.AsNoTracking().Include(o => o.Items).ThenInclude(i => i.Addons).Include(o => o.Payments)
                .Where(o => o.CustomerId == id).OrderByDescending(o => o.CreatedAt).Take(50).AsSplitQuery().ToListAsync(ct))
            .Select(o => o.ToDto()));

        g.MapPost("/", async (CustomerUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var c = new Customer { Name = string.Empty };
            Apply(c, req);
            db.Customers.Add(c);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/customers/{c.Id}", c.ToDto());
        });

        g.MapPut("/{id:guid}", async (Guid id, CustomerUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var c = Guard.Found(await db.Customers.FindAsync([id], ct), "Cliente");
            Apply(c, req);
            c.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return c.ToDto();
        });

        // Recebe pagamento de conta no fiado. Em dinheiro, entra no caixa aberto como suprimento.
        g.MapPost("/{id:guid}/settle", async (Guid id, CustomerSettleRequest req, HttpContext http, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var c = Guard.Found(await db.Customers.FindAsync([id], ct), "Cliente");
            Guard.Positive(req.Amount, "valor");
            if (req.Method == PaymentMethod.Fiado) throw new DomainException("Escolha como o cliente está pagando.");
            if (req.Amount > c.Balance) throw new DomainException($"O cliente deve apenas {c.Balance:N2}.");

            c.Balance -= req.Amount;
            var entry = new FinancialEntry
            {
                Type = FinancialEntryType.Receita,
                Category = "Recebimento de fiado",
                Description = $"Fiado - {c.Name}",
                Amount = req.Amount,
                DueDate = clock.Today,
                CustomerId = c.Id,
                UserId = http.User.UserId()
            };
            entry.MarkPaid(clock.Today, req.Method);
            db.FinancialEntries.Add(entry);

            if (req.Method == PaymentMethod.Dinheiro &&
                await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Aberto, ct) is { } session)
            {
                db.CashMovements.Add(new CashMovement
                {
                    CashSessionId = session.Id, Type = CashMovementType.Suprimento, Amount = req.Amount,
                    Reason = $"Recebimento de fiado - {c.Name}", UserId = http.User.UserId()
                });
            }
            await db.SaveChangesAsync(ct);
            return c.ToDto();
        }).RequireAuthorization(Policies.Cashier);
    }

    private static void Apply(Customer c, CustomerUpsertRequest req)
    {
        Guard.Required(req.Name, "nome");
        c.Name = req.Name.Trim();
        c.Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : new string(req.Phone.Where(char.IsDigit).ToArray());
        c.Document = req.Document;
        c.Address = req.Address;
        c.Neighborhood = req.Neighborhood;
        c.AddressReference = req.AddressReference;
        c.Notes = req.Notes;
        c.BirthDate = req.BirthDate;
        c.Active = req.Active;
    }
}
