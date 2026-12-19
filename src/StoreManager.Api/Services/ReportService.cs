using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Enums;
using StoreManager.Domain.Services;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Services;

/// <summary>Relatórios de vendas e resultado por período, comparações e painel do dia.</summary>
public sealed class ReportService(AppDbContext db, StoreClock clock)
{
    public async Task<PeriodSummaryDto> SummaryAsync(DateOnly from, DateOnly to, CancellationToken ct, int topProducts = 10)
    {
        if (to < from) (from, to) = (to, from);

        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.BusinessDate >= from && o.BusinessDate <= to
                        && (o.Status == OrderStatus.Finalizado || o.Status == OrderStatus.Cancelado))
            .Select(o => new
            {
                o.Id, o.Status, o.Type, o.BusinessDate, o.Subtotal, o.Discount, o.ServiceFee,
                o.DeliveryFee, o.Total, o.EstimatedCost, o.ClosedAt, o.CreatedAt
            })
            .ToListAsync(ct);

        var done = orders.Where(o => o.Status == OrderStatus.Finalizado).ToList();
        var canceled = orders.Where(o => o.Status == OrderStatus.Cancelado).ToList();

        var netSales = done.Sum(o => o.Total);
        var cost = done.Sum(o => o.EstimatedCost);
        // CMV considera só os produtos; a taxa de entrega não entra na margem.
        var productRevenue = netSales - done.Sum(o => o.DeliveryFee);
        var grossProfit = productRevenue - cost;

        var finalizedQuery = db.Orders.Where(o => o.BusinessDate >= from && o.BusinessDate <= to && o.Status == OrderStatus.Finalizado);

        var payments = await db.Payments.AsNoTracking()
            .Where(p => finalizedQuery.Any(o => o.Id == p.OrderId))
            .GroupBy(p => p.Method)
            .Select(g => new PaymentTotalDto(g.Key, g.Sum(p => p.Amount), g.Count()))
            .ToListAsync(ct);

        var top = await db.OrderItems.AsNoTracking()
            .Where(i => i.Status != OrderItemStatus.Cancelado && finalizedQuery.Any(o => o.Id == i.OrderId))
            .GroupBy(i => new { i.ProductId, i.ProductName })
            .Select(g => new { g.Key.ProductId, g.Key.ProductName, Quantity = g.Sum(i => i.Quantity), Revenue = g.Sum(i => i.Total) })
            .OrderByDescending(x => x.Revenue)
            .Take(topProducts)
            .ToListAsync(ct);

        var financial = await db.FinancialEntries.AsNoTracking()
            .Where(f => f.Status == FinancialEntryStatus.Pago && f.PaidDate >= from && f.PaidDate <= to)
            .GroupBy(f => new { f.Type, f.Category })
            .Select(g => new { g.Key.Type, g.Key.Category, Amount = g.Sum(f => f.Amount) })
            .ToListAsync(ct);

        var otherIncome = financial.Where(f => f.Type == FinancialEntryType.Receita).Sum(f => f.Amount);
        var expenses = financial.Where(f => f.Type == FinancialEntryType.Despesa).Sum(f => f.Amount);

        var byDay = new List<DailySalesDto>();
        for (var d = from; d <= to && byDay.Count < 400; d = d.AddDays(1))
        {
            var day = done.Where(o => o.BusinessDate == d).ToList();
            byDay.Add(new DailySalesDto(d, day.Sum(o => o.Total), day.Count));
        }

        var byHour = done
            .GroupBy(o => clock.ToLocal(o.ClosedAt ?? o.CreatedAt).Hour)
            .Select(g => new HourlySalesDto(g.Key, g.Sum(o => o.Total), g.Count()))
            .OrderBy(h => h.Hour)
            .ToList();

        return new PeriodSummaryDto(
            from, to,
            GrossSales: done.Sum(o => o.Subtotal),
            Discounts: done.Sum(o => o.Discount),
            ServiceFees: done.Sum(o => o.ServiceFee),
            DeliveryFees: done.Sum(o => o.DeliveryFee),
            NetSales: netSales,
            OrdersCount: done.Count,
            AverageTicket: Metrics.SafeDivide(netSales, done.Count),
            CanceledCount: canceled.Count,
            CanceledAmount: canceled.Sum(o => o.Total),
            EstimatedCost: cost,
            GrossProfit: grossProfit,
            GrossMarginPercent: productRevenue == 0 ? 0 : Math.Round(grossProfit / productRevenue * 100, 1),
            OtherIncome: otherIncome,
            Expenses: expenses,
            NetResult: netSales + otherIncome - expenses,
            ByPaymentMethod: payments.OrderByDescending(p => p.Amount).ToList(),
            ByOrderType: done.GroupBy(o => o.Type)
                .Select(g => new OrderTypeTotalDto(g.Key, g.Sum(o => o.Total), g.Count()))
                .OrderByDescending(x => x.Sales).ToList(),
            TopProducts: top.Select(t => new ProductRankingDto(t.ProductId, t.ProductName, t.Quantity, t.Revenue)).ToList(),
            ByDay: byDay,
            ByHour: byHour,
            ExpensesByCategory: financial.Where(f => f.Type == FinancialEntryType.Despesa)
                .GroupBy(f => f.Category)
                .Select(g => new CategoryTotalDto(g.Key, g.Sum(f => f.Amount)))
                .OrderByDescending(x => x.Amount).ToList());
    }

    public async Task<PeriodComparisonDto> CompareAsync(DateOnly from, DateOnly to, DateOnly? compareFrom, DateOnly? compareTo, CancellationToken ct)
    {
        if (to < from) (from, to) = (to, from);
        var (pf, pt) = compareFrom is { } cf && compareTo is { } ctTo ? (cf, ctTo) : Metrics.PreviousPeriod(from, to);
        var current = await SummaryAsync(from, to, ct);
        var previous = await SummaryAsync(pf, pt, ct);

        MetricComparisonDto M(string name, decimal c, decimal p) => new(name, c, p, Metrics.PercentChange(p, c));
        var metrics = new List<MetricComparisonDto>
        {
            M("Faturamento líquido", current.NetSales, previous.NetSales),
            M("Pedidos", current.OrdersCount, previous.OrdersCount),
            M("Ticket médio", current.AverageTicket, previous.AverageTicket),
            M("Descontos", current.Discounts, previous.Discounts),
            M("Custo estimado (CMV)", current.EstimatedCost, previous.EstimatedCost),
            M("Lucro bruto", current.GrossProfit, previous.GrossProfit),
            M("Outras receitas", current.OtherIncome, previous.OtherIncome),
            M("Despesas pagas", current.Expenses, previous.Expenses),
            M("Resultado (entradas - saídas)", current.NetResult, previous.NetResult),
            M("Cancelamentos", current.CanceledAmount, previous.CanceledAmount)
        };
        return new PeriodComparisonDto(current, previous, metrics);
    }

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var todaySummary = await SummaryAsync(today, today, ct, topProducts: 5);
        var yesterday = await SalesOfAsync(today.AddDays(-1), today.AddDays(-1), ct);
        var lastWeek = await SalesOfAsync(today.AddDays(-7), today.AddDays(-7), ct);

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var month = await SalesOfAsync(monthStart, today, ct);
        var prevMonthStart = monthStart.AddMonths(-1);
        var prevMonthSameDay = prevMonthStart.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(prevMonthStart.Year, prevMonthStart.Month)) - 1);
        var prevMonth = await SalesOfAsync(prevMonthStart, prevMonthSameDay, ct);

        var openOrders = await db.Orders.CountAsync(o => o.Status != OrderStatus.Finalizado && o.Status != OrderStatus.Cancelado, ct);
        var cashOpen = await db.CashSessions.AnyAsync(s => s.Status == CashSessionStatus.Aberto, ct);

        var lowStock = (await db.StockItems.AsNoTracking()
                .Where(s => s.Active && s.MinimumQuantity > 0 && s.CurrentQuantity <= s.MinimumQuantity)
                .OrderBy(s => s.Name).Take(20).ToListAsync(ct))
            .Select(s => s.ToDto()).ToList();

        var limit = today.AddDays(7);
        var bills = (await db.FinancialEntries.AsNoTracking()
                .Where(f => f.Type == FinancialEntryType.Despesa && f.Status == FinancialEntryStatus.Pendente && f.DueDate <= limit)
                .OrderBy(f => f.DueDate).Take(20).ToListAsync(ct))
            .Select(f => f.ToDto(today)).ToList();

        return new DashboardDto(
            todaySummary.NetSales,
            todaySummary.OrdersCount,
            todaySummary.AverageTicket,
            Metrics.PercentChange(yesterday, todaySummary.NetSales),
            Metrics.PercentChange(lastWeek, todaySummary.NetSales),
            month,
            Metrics.PercentChange(prevMonth, month),
            openOrders,
            cashOpen,
            lowStock,
            bills,
            todaySummary.TopProducts,
            todaySummary.ByHour);
    }

    private async Task<decimal> SalesOfAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.Orders.Where(o => o.BusinessDate >= from && o.BusinessDate <= to && o.Status == OrderStatus.Finalizado)
            .SumAsync(o => (decimal?)o.Total, ct) ?? 0;
}
