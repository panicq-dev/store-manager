using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record OrderItemAddonInput(Guid AddonId, int Quantity = 1);

public sealed record OrderItemInput(
    Guid ProductId,
    decimal Quantity,
    Guid? ProductSizeId = null,
    string? Notes = null,
    IReadOnlyList<OrderItemAddonInput>? Addons = null,
    Guid? Id = null);

public sealed record OrderCreateRequest(
    OrderType Type,
    string? Identifier,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? DeliveryAddress,
    string? Notes,
    decimal? DeliveryFee,
    IReadOnlyList<OrderItemInput>? Items,
    Guid? Id = null);

public sealed record OrderUpdateRequest(
    string? Identifier,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? DeliveryAddress,
    string? Notes,
    decimal Discount,
    decimal ServiceFee,
    decimal DeliveryFee);

public sealed record OrderStatusRequest(OrderStatus Status);

public sealed record PaymentRequest(PaymentMethod Method, decimal Amount);

public sealed record CancelRequest(string Reason);

public sealed record OrderItemAddonDto(Guid AddonId, string Name, decimal UnitPrice, int Quantity);

public sealed record OrderItemDto(
    Guid Id,
    Guid ProductId,
    Guid? ProductSizeId,
    string ProductName,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total,
    string? Notes,
    OrderItemStatus Status,
    PrintSector PrintSector,
    IReadOnlyList<OrderItemAddonDto> Addons);

public sealed record PaymentDto(Guid Id, PaymentMethod Method, decimal Amount, decimal Tendered, decimal Change, DateTimeOffset CreatedAt);

public sealed record OrderDto(
    Guid Id,
    int Number,
    DateOnly BusinessDate,
    OrderType Type,
    OrderStatus Status,
    string? Identifier,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? DeliveryAddress,
    string? Notes,
    decimal Subtotal,
    decimal Discount,
    decimal ServiceFee,
    decimal DeliveryFee,
    decimal Total,
    decimal PaidAmount,
    decimal RemainingAmount,
    decimal ChangeAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt,
    string? CancelReason,
    bool CreatedOffline,
    IReadOnlyList<OrderItemDto> Items,
    IReadOnlyList<PaymentDto> Payments);

/// <summary>Venda feita sem internet: o pedido completo, já pago, enviado quando a conexão volta.
/// O Id gerado no cliente torna o envio idempotente.</summary>
public sealed record OfflineSaleRequest(
    Guid Id,
    DateTimeOffset CreatedAt,
    OrderType Type,
    string? Identifier,
    Guid? CustomerId,
    string? CustomerName,
    string? Notes,
    decimal Discount,
    decimal DeliveryFee,
    IReadOnlyList<OrderItemInput> Items,
    IReadOnlyList<PaymentRequest> Payments);

public sealed record KitchenItemStatusRequest(OrderItemStatus Status);

public sealed record KitchenTicketDto(
    Guid OrderId,
    int Number,
    OrderType Type,
    string? Identifier,
    string? CustomerName,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderItemDto> Items);
