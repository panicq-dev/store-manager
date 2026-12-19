using StoreManager.Domain.Common;
using StoreManager.Domain.Enums;

namespace StoreManager.Domain.Entities;

/// <summary>Insumo ou mercadoria controlada em estoque.</summary>
public class StockItem : Entity
{
    public required string Name { get; set; }
    public MeasureUnit Unit { get; set; } = MeasureUnit.Unidade;
    public decimal CurrentQuantity { get; set; }
    public decimal MinimumQuantity { get; set; }
    /// <summary>Custo médio ponderado por unidade de medida.</summary>
    public decimal AverageCost { get; set; }
    public Guid? DefaultSupplierId { get; set; }
    public bool Active { get; set; } = true;

    public bool IsBelowMinimum => MinimumQuantity > 0 && CurrentQuantity <= MinimumQuantity;

    /// <summary>Aplica uma movimentação, recalculando o custo médio em entradas.</summary>
    public void Apply(decimal signedQuantity, decimal? unitCost = null)
    {
        if (signedQuantity > 0 && unitCost is { } cost && cost >= 0)
        {
            var currentQty = Math.Max(CurrentQuantity, 0);
            var totalQty = currentQty + signedQuantity;
            AverageCost = totalQty == 0
                ? cost
                : Math.Round((currentQty * AverageCost + signedQuantity * cost) / totalQty, 4);
        }

        CurrentQuantity += signedQuantity;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

public class StockMovement : Entity
{
    public Guid StockItemId { get; set; }
    public StockItem? StockItem { get; set; }
    public StockMovementType Type { get; set; }
    /// <summary>Quantidade com sinal: positiva entra, negativa sai.</summary>
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal BalanceAfter { get; set; }
    public string? Reason { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? PurchaseId { get; set; }
    public Guid? UserId { get; set; }
}

public class Supplier : Entity
{
    public required string Name { get; set; }
    public string? Document { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Entrada de mercadoria/compra de fornecedor. Gera movimentações de estoque e uma despesa.</summary>
public class Purchase : Entity
{
    public Guid? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public decimal Total { get; set; }
    public string? Notes { get; set; }
    public Guid? FinancialEntryId { get; set; }
    public Guid? UserId { get; set; }
    public List<PurchaseItem> Items { get; set; } = [];
}

public class PurchaseItem : Entity
{
    public Guid PurchaseId { get; set; }
    public Guid StockItemId { get; set; }
    public StockItem? StockItem { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Total => Math.Round(Quantity * UnitCost, 2);
}
