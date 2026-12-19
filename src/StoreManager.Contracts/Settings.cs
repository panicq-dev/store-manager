namespace StoreManager.Contracts;

public sealed record StoreSettingsDto(
    string StoreName,
    string? LegalName,
    string? Document,
    string? Phone,
    string? Address,
    string? City,
    string? ReceiptFooter,
    string? PixKey,
    string? PixMerchantName,
    string? PixMerchantCity,
    decimal ServiceFeePercent,
    decimal DefaultDeliveryFee,
    decimal LoyaltyPointsPerReal);

public sealed record PixPayloadResponse(string Payload, decimal? Amount);
