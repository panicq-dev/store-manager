using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;

namespace StoreManager.Domain.Services;

public sealed record AddonSelection(Addon Addon, int Quantity);

public sealed record PricedAddon(Guid AddonId, string Name, decimal UnitPrice, int Quantity);

/// <summary>Valida e precifica complementos de um grupo (mínimo, máximo e itens grátis).
/// Os complementos grátis são aplicados primeiro aos mais caros, o que favorece o cliente.</summary>
public static class AddonPricing
{
    public static IReadOnlyList<PricedAddon> Price(AddonGroup group, IReadOnlyCollection<AddonSelection> selections)
    {
        var total = selections.Sum(s => s.Quantity);
        if (total < group.MinSelect)
            throw new DomainException($"Escolha pelo menos {group.MinSelect} item(ns) em \"{group.Name}\".");
        if (group.MaxSelect > 0 && total > group.MaxSelect)
            throw new DomainException($"Escolha no máximo {group.MaxSelect} item(ns) em \"{group.Name}\".");

        var free = Math.Max(group.FreeQuantity, 0);
        var result = new List<PricedAddon>();
        foreach (var sel in selections.Where(s => s.Quantity > 0).OrderByDescending(s => s.Addon.Price))
        {
            var freeHere = Math.Min(free, sel.Quantity);
            free -= freeHere;
            if (freeHere > 0)
                result.Add(new PricedAddon(sel.Addon.Id, sel.Addon.Name, 0m, freeHere));
            var paid = sel.Quantity - freeHere;
            if (paid > 0)
                result.Add(new PricedAddon(sel.Addon.Id, sel.Addon.Name, sel.Addon.Price, paid));
        }
        return result;
    }
}
