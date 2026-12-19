using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record CashOpenRequest(decimal OpeningAmount);

public sealed record CashMovementRequest(CashMovementType Type, decimal Amount, string Reason);

public sealed record CashCloseRequest(decimal CountedAmount, string? Notes);

public sealed record CashMovementDto(Guid Id, CashMovementType Type, decimal Amount, string Reason, DateTimeOffset CreatedAt);

public sealed record PaymentTotalDto(PaymentMethod Method, decimal Amount, int Count);

public sealed record CashSessionDto(
    Guid Id,
    CashSessionStatus Status,
    string? OpenedByName,
    DateTimeOffset OpenedAt,
    decimal OpeningAmount,
    DateTimeOffset? ClosedAt,
    decimal? CountedAmount,
    decimal ExpectedAmount,
    decimal? Difference,
    decimal TotalSales,
    int OrdersCount,
    string? Notes,
    IReadOnlyList<PaymentTotalDto> Payments,
    IReadOnlyList<CashMovementDto> Movements);
