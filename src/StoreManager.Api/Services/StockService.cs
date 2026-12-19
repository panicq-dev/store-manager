using Microsoft.EntityFrameworkCore;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Services;

/// <summary>Movimenta o estoque: entradas, perdas, inventário e baixa automática pela ficha técnica.</summary>
public sealed class StockService(AppDbContext db)
{
    public StockMovement Move(StockItem item, StockMovementType type, decimal signedQuantity, decimal? unitCost,
        string? reason, Guid? userId, Guid? orderId = null, Guid? purchaseId = null)
    {
        item.Apply(signedQuantity, type == StockMovementType.Entrada ? unitCost : null);
        var movement = new StockMovement
        {
            StockItemId = item.Id,
            StockItem = item,
            Type = type,
            Quantity = signedQuantity,
            UnitCost = unitCost ?? item.AverageCost,
            BalanceAfter = item.CurrentQuantity,
            Reason = reason,
            UserId = userId,
            OrderId = orderId,
            PurchaseId = purchaseId
        };
        db.StockMovements.Add(movement);
        return movement;
    }

    /// <summary>Baixa os insumos consumidos por um pedido e devolve o custo estimado (CMV).</summary>
    public async Task<decimal> ConsumeForOrderAsync(Order order, Guid? userId, CancellationToken ct)
    {
        var items = order.Items.Where(i => i.Status != OrderItemStatus.Cancelado).ToList();
        if (items.Count == 0) return 0;

        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var recipes = await db.RecipeItems.Where(r => productIds.Contains(r.ProductId)).ToListAsync(ct);
        var sizeIds = items.Where(i => i.ProductSizeId != null).Select(i => i.ProductSizeId!.Value).Distinct().ToList();
        var sizes = await db.ProductSizes.Where(s => sizeIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var addonIds = items.SelectMany(i => i.Addons).Select(a => a.AddonId).Distinct().ToList();
        var addons = await db.Addons.Where(a => addonIds.Contains(a.Id) && a.StockItemId != null).ToDictionaryAsync(a => a.Id, ct);

        var consumption = new Dictionary<Guid, decimal>();
        void Add(Guid stockItemId, decimal qty)
        {
            if (qty == 0) return;
            consumption[stockItemId] = consumption.GetValueOrDefault(stockItemId) + qty;
        }

        foreach (var item in items)
        {
            var factor = item.ProductSizeId is { } sid && sizes.TryGetValue(sid, out var size) ? size.RecipeFactor : 1m;
            foreach (var r in recipes.Where(r => r.ProductId == item.ProductId))
            {
                if (r.ProductSizeId is null)
                    Add(r.StockItemId, r.Quantity * factor * item.Quantity);
                else if (r.ProductSizeId == item.ProductSizeId)
                    Add(r.StockItemId, r.Quantity * item.Quantity);
            }
            foreach (var a in item.Addons)
                if (addons.TryGetValue(a.AddonId, out var addon))
                    Add(addon.StockItemId!.Value, addon.StockQuantity * a.Quantity * item.Quantity);
        }

        if (consumption.Count == 0) return 0;
        var stockIds = consumption.Keys.ToList();
        var stockItems = await db.StockItems.Where(s => stockIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);

        decimal cost = 0;
        foreach (var (stockItemId, qty) in consumption)
        {
            if (!stockItems.TryGetValue(stockItemId, out var stock)) continue;
            cost += qty * stock.AverageCost;
            Move(stock, StockMovementType.Venda, -qty, stock.AverageCost, $"Pedido #{order.Number}", userId, order.Id);
        }
        return Math.Round(cost, 2);
    }

    /// <summary>Devolve ao estoque o que foi baixado por um pedido cancelado depois de finalizado.</summary>
    public async Task ReverseOrderAsync(Order order, Guid? userId, CancellationToken ct)
    {
        var movements = await db.StockMovements.Include(m => m.StockItem)
            .Where(m => m.OrderId == order.Id && m.Type == StockMovementType.Venda)
            .ToListAsync(ct);
        foreach (var m in movements.Where(m => m.StockItem != null))
            Move(m.StockItem!, StockMovementType.Estorno, -m.Quantity, m.UnitCost, $"Cancelamento do pedido #{order.Number}", userId, order.Id);
    }
}
