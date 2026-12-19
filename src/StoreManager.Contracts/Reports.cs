using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record ProductRankingDto(Guid ProductId, string Name, decimal Quantity, decimal Revenue);

public sealed record DailySalesDto(DateOnly Date, decimal Sales, int Orders);

public sealed record HourlySalesDto(int Hour, decimal Sales, int Orders);

public sealed record OrderTypeTotalDto(OrderType Type, decimal Sales, int Orders);

public sealed record CategoryTotalDto(string Category, decimal Amount);

public sealed record PeriodSummaryDto(
    DateOnly From,
    DateOnly To,
    decimal GrossSales,
    decimal Discounts,
    decimal ServiceFees,
    decimal DeliveryFees,
    decimal NetSales,
    int OrdersCount,
    decimal AverageTicket,
    int CanceledCount,
    decimal CanceledAmount,
    decimal EstimatedCost,
    decimal GrossProfit,
    decimal GrossMarginPercent,
    decimal OtherIncome,
    decimal Expenses,
    /// <summary>Entradas (vendas + outras receitas pagas) menos saídas (despesas pagas).</summary>
    decimal NetResult,
    IReadOnlyList<PaymentTotalDto> ByPaymentMethod,
    IReadOnlyList<OrderTypeTotalDto> ByOrderType,
    IReadOnlyList<ProductRankingDto> TopProducts,
    IReadOnlyList<DailySalesDto> ByDay,
    IReadOnlyList<HourlySalesDto> ByHour,
    IReadOnlyList<CategoryTotalDto> ExpensesByCategory);

public sealed record MetricComparisonDto(string Metric, decimal Current, decimal Previous, decimal? ChangePercent);

public sealed record PeriodComparisonDto(PeriodSummaryDto Current, PeriodSummaryDto Previous, IReadOnlyList<MetricComparisonDto> Metrics);

public sealed record DashboardDto(
    decimal TodaySales,
    int TodayOrders,
    decimal TodayAverageTicket,
    decimal? ChangeVsYesterday,
    decimal? ChangeVsLastWeek,
    decimal MonthSales,
    decimal? MonthChangeVsPrevious,
    int OpenOrders,
    bool CashOpen,
    IReadOnlyList<StockItemDto> LowStock,
    IReadOnlyList<FinancialEntryDto> BillsDueSoon,
    IReadOnlyList<ProductRankingDto> TopProductsToday,
    IReadOnlyList<HourlySalesDto> TodayByHour);
