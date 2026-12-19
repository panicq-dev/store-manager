using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class CashEndpoints
{
    public static void MapCashEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/cash").WithTags("Caixa").RequireAuthorization(Policies.Cashier);

        g.MapGet("/current", async (AppDbContext db, CancellationToken ct) =>
        {
            var session = await db.CashSessions.Include(s => s.Movements)
                .FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Aberto, ct);
            return session is null ? Results.NoContent() : Results.Ok(await SummaryAsync(db, session, ct));
        });

        g.MapPost("/open", async (CashOpenRequest req, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            Guard.NotNegative(req.OpeningAmount, "fundo de troco");
            if (await db.CashSessions.AnyAsync(s => s.Status == CashSessionStatus.Aberto, ct))
                throw new DomainException("Já existe um caixa aberto.");
            var session = new CashSession
            {
                OpenedByUserId = http.User.UserId() ?? Guid.Empty,
                OpenedByName = http.User.DisplayName(),
                OpeningAmount = req.OpeningAmount
            };
            db.CashSessions.Add(session);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await SummaryAsync(db, session, ct));
        });

        g.MapPost("/movements", async (CashMovementRequest req, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Positive(req.Amount, "valor");
            Guard.Required(req.Reason, "motivo");
            var session = await db.CashSessions.Include(s => s.Movements)
                .FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Aberto, ct)
                ?? throw new DomainException("Nenhum caixa aberto.");
            var movement = new CashMovement
            {
                CashSessionId = session.Id, Type = req.Type, Amount = req.Amount, Reason = req.Reason.Trim(),
                UserId = http.User.UserId()
            };
            session.Movements.Add(movement);
            db.CashMovements.Add(movement);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await SummaryAsync(db, session, ct));
        });

        g.MapPost("/close", async (CashCloseRequest req, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            Guard.NotNegative(req.CountedAmount, "valor contado");
            var session = await db.CashSessions.Include(s => s.Movements)
                .FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Aberto, ct)
                ?? throw new DomainException("Nenhum caixa aberto.");
            var pending = await db.Orders.CountAsync(o => o.CashSessionId == session.Id
                && o.Status != OrderStatus.Finalizado && o.Status != OrderStatus.Cancelado
                && o.Payments.Any(), ct);
            if (pending > 0)
                throw new DomainException($"Há {pending} pedido(s) com pagamento parcial neste caixa. Feche-os antes.");

            var cashSales = await CashSalesAsync(db, session.Id, ct);
            session.Close(http.User.UserId() ?? Guid.Empty, req.CountedAmount, cashSales, req.Notes);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await SummaryAsync(db, session, ct));
        });

        g.MapGet("/sessions", async (DateOnly? from, DateOnly? to, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var start = from ?? clock.Today.AddDays(-30);
            var end = to ?? clock.Today;
            var startUtc = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var endUtc = new DateTimeOffset(end.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            var sessions = await db.CashSessions.Include(s => s.Movements)
                .Where(s => s.OpenedAt >= startUtc && s.OpenedAt < endUtc)
                .OrderByDescending(s => s.OpenedAt).ToListAsync(ct);
            var result = new List<CashSessionDto>();
            foreach (var s in sessions.Where(s => clock.LocalDate(s.OpenedAt) >= start && clock.LocalDate(s.OpenedAt) <= end))
                result.Add(await SummaryAsync(db, s, ct));
            return result;
        }).RequireAuthorization(Policies.Management);

        g.MapGet("/sessions/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var s = Guard.Found(await db.CashSessions.Include(x => x.Movements).FirstOrDefaultAsync(x => x.Id == id, ct), "Caixa");
            return await SummaryAsync(db, s, ct);
        });
    }

    private static IQueryable<Payment> ValidPayments(AppDbContext db, Guid sessionId) =>
        db.Payments.Where(p => p.CashSessionId == sessionId
            && db.Orders.Any(o => o.Id == p.OrderId && o.Status != OrderStatus.Cancelado));

    private static async Task<decimal> CashSalesAsync(AppDbContext db, Guid sessionId, CancellationToken ct) =>
        await ValidPayments(db, sessionId).Where(p => p.Method == PaymentMethod.Dinheiro)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0;

    public static async Task<CashSessionDto> SummaryAsync(AppDbContext db, CashSession s, CancellationToken ct)
    {
        var payments = await ValidPayments(db, s.Id)
            .GroupBy(p => p.Method)
            .Select(g => new PaymentTotalDto(g.Key, g.Sum(p => p.Amount), g.Count()))
            .ToListAsync(ct);
        var orders = await db.Orders.CountAsync(o => o.CashSessionId == s.Id && o.Status == OrderStatus.Finalizado, ct);
        var cashSales = payments.Where(p => p.Method == PaymentMethod.Dinheiro).Sum(p => p.Amount);
        var expected = s.ExpectedAmount ?? s.CalculateExpectedCash(cashSales);

        return new CashSessionDto(
            s.Id, s.Status, s.OpenedByName, s.OpenedAt, s.OpeningAmount, s.ClosedAt, s.CountedAmount,
            Math.Round(expected, 2), s.Difference, payments.Sum(p => p.Amount), orders, s.Notes,
            payments.OrderByDescending(p => p.Amount).ToList(),
            s.Movements.OrderBy(m => m.CreatedAt).Select(m => new CashMovementDto(m.Id, m.Type, m.Amount, m.Reason, m.CreatedAt)).ToList());
    }
}
