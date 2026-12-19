using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class FinancialEndpoints
{
    public static void MapFinancialEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/financial").WithTags("Financeiro").RequireAuthorization(Policies.Management);

        g.MapGet("/categories", () => new { Expense = FinancialCategories.Expense, Income = FinancialCategories.Income });

        g.MapGet("/", async (DateOnly? from, DateOnly? to, FinancialEntryType? type, FinancialEntryStatus? status, bool? overdue,
            AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var today = clock.Today;
            var q = db.FinancialEntries.AsNoTracking().AsQueryable();
            if (overdue == true)
            {
                q = q.Where(f => f.Status == FinancialEntryStatus.Pendente && f.DueDate < today);
            }
            else
            {
                var start = from ?? new DateOnly(today.Year, today.Month, 1);
                var end = to ?? start.AddMonths(1).AddDays(-1);
                q = q.Where(f => f.DueDate >= start && f.DueDate <= end);
            }
            if (type is { } t) q = q.Where(f => f.Type == t);
            if (status is { } s) q = q.Where(f => f.Status == s);
            return (await q.OrderBy(f => f.DueDate).ThenBy(f => f.Description).ToListAsync(ct)).Select(f => f.ToDto(today));
        });

        g.MapPost("/", async (FinancialEntryUpsertRequest req, HttpContext http, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            Validate(req);
            var repeat = Math.Clamp(req.RepeatMonths, 1, 36);
            var created = new List<FinancialEntry>();
            for (var i = 0; i < repeat; i++)
            {
                var entry = new FinancialEntry { Description = string.Empty, UserId = http.User.UserId() };
                Apply(entry, req);
                entry.DueDate = req.DueDate.AddMonths(i);
                if (repeat > 1) entry.Description = $"{req.Description.Trim()} ({i + 1}/{repeat})";
                if (req.Paid && i == 0) entry.MarkPaid(req.PaidDate ?? clock.Today, req.PaymentMethod);
                db.FinancialEntries.Add(entry);
                created.Add(entry);
            }
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/financial", created.Select(e => e.ToDto(clock.Today)).ToList());
        });

        g.MapPut("/{id:guid}", async (Guid id, FinancialEntryUpsertRequest req, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            Validate(req);
            var entry = Guard.Found(await db.FinancialEntries.FindAsync([id], ct), "Lançamento");
            Apply(entry, req);
            if (req.Paid && entry.Status != FinancialEntryStatus.Pago) entry.MarkPaid(req.PaidDate ?? clock.Today, req.PaymentMethod);
            if (!req.Paid && entry.Status == FinancialEntryStatus.Pago)
            {
                entry.Status = FinancialEntryStatus.Pendente;
                entry.PaidDate = null;
            }
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return entry.ToDto(clock.Today);
        });

        g.MapPost("/{id:guid}/pay", async (Guid id, FinancialPayRequest req, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var entry = Guard.Found(await db.FinancialEntries.FindAsync([id], ct), "Lançamento");
            entry.MarkPaid(req.PaidDate ?? clock.Today, req.Method);
            await db.SaveChangesAsync(ct);
            return entry.ToDto(clock.Today);
        });

        g.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var entry = Guard.Found(await db.FinancialEntries.FindAsync([id], ct), "Lançamento");
            entry.Status = FinancialEntryStatus.Cancelado;
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static void Validate(FinancialEntryUpsertRequest req)
    {
        Guard.Required(req.Description, "descrição");
        Guard.Positive(req.Amount, "valor");
    }

    private static void Apply(FinancialEntry e, FinancialEntryUpsertRequest req)
    {
        e.Type = req.Type;
        e.Description = req.Description.Trim();
        e.Category = string.IsNullOrWhiteSpace(req.Category) ? "Outros" : req.Category.Trim();
        e.Amount = req.Amount;
        e.DueDate = req.DueDate;
        e.SupplierId = req.SupplierId;
        e.Notes = req.Notes;
        if (req.PaymentMethod is { } m) e.PaymentMethod = m;
    }
}
