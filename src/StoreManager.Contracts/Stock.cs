using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record StockItemDto(
    Guid Id,
    string Name,
    MeasureUnit Unit,
    decimal CurrentQuantity,
    decimal MinimumQuantity,
    decimal AverageCost,
    decimal StockValue,
    bool BelowMinimum,
    Guid? DefaultSupplierId,
    bool Active);

public sealed record StockItemUpsertRequest(string Name, MeasureUnit Unit, decimal MinimumQuantity, decimal AverageCost, Guid? DefaultSupplierId, bool Active = true, decimal? InitialQuantity = null);

/// <summary>Ajuste manual. Entrada: soma Quantity com UnitCost. Perda: subtrai Quantity.
/// Ajuste: Quantity é o saldo contado no inventário.</summary>
public sealed record StockAdjustRequest(StockMovementType Type, decimal Quantity, decimal? UnitCost, string? Reason);

public sealed record StockMovementDto(
    Guid Id,
    Guid StockItemId,
    string StockItemName,
    StockMovementType Type,
    decimal Quantity,
    decimal UnitCost,
    decimal BalanceAfter,
    string? Reason,
    Guid? OrderId,
    DateTimeOffset CreatedAt);

public sealed record SupplierDto(Guid Id, string Name, string? Document, string? Phone, string? Email, string? Notes, bool Active);

public sealed record SupplierUpsertRequest(string Name, string? Document, string? Phone, string? Email, string? Notes, bool Active = true);

public sealed record PurchaseItemInput(Guid StockItemId, decimal Quantity, decimal UnitCost);

public sealed record PurchaseCreateRequest(
    Guid? SupplierId,
    string? InvoiceNumber,
    DateOnly Date,
    string? Notes,
    IReadOnlyList<PurchaseItemInput> Items,
    bool RegisterExpense = true,
    DateOnly? DueDate = null,
    bool AlreadyPaid = false,
    PaymentMethod? PaymentMethod = null);

public sealed record PurchaseItemDto(Guid StockItemId, string StockItemName, decimal Quantity, decimal UnitCost, decimal Total);

public sealed record PurchaseDto(Guid Id, Guid? SupplierId, string? SupplierName, string? InvoiceNumber, DateOnly Date, decimal Total, string? Notes, IReadOnlyList<PurchaseItemDto> Items);
