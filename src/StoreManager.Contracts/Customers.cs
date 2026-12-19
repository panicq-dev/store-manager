using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record CustomerDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Document,
    string? Address,
    string? Neighborhood,
    string? AddressReference,
    string? Notes,
    DateOnly? BirthDate,
    decimal LoyaltyPoints,
    decimal Balance,
    bool Active);

public sealed record CustomerUpsertRequest(
    string Name,
    string? Phone,
    string? Document,
    string? Address,
    string? Neighborhood,
    string? AddressReference,
    string? Notes,
    DateOnly? BirthDate,
    bool Active = true);

/// <summary>Recebimento de conta no fiado.</summary>
public sealed record CustomerSettleRequest(decimal Amount, PaymentMethod Method);
