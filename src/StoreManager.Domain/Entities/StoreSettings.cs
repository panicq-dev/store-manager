using StoreManager.Domain.Common;

namespace StoreManager.Domain.Entities;

/// <summary>Dados da loja usados em cupons, Pix e regras de venda.</summary>
public class StoreSettings : Entity
{
    public string StoreName { get; set; } = "Minha Loja";
    public string? LegalName { get; set; }
    public string? Document { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? ReceiptFooter { get; set; } = "Obrigado pela preferência!";

    /// <summary>Chave Pix (CPF, CNPJ, e-mail, telefone ou aleatória) para gerar QR Code de cobrança.</summary>
    public string? PixKey { get; set; }
    public string? PixMerchantName { get; set; }
    public string? PixMerchantCity { get; set; }

    /// <summary>Taxa de serviço sugerida para mesas (ex.: 10 = 10%).</summary>
    public decimal ServiceFeePercent { get; set; }
    public decimal DefaultDeliveryFee { get; set; }
    /// <summary>Pontos de fidelidade ganhos por real gasto (0 desativa o programa).</summary>
    public decimal LoyaltyPointsPerReal { get; set; }
}
