using StoreManager.Core.Data;

namespace StoreManager.Core.Services;

public static class Kitchen
{
    /// <summary>
    /// Itens que entraram (ou aumentaram) entre a versão antiga e a nova da comanda. É isso que vai para a cozinha.
    /// </summary>
    public static List<SaleItem> NewItems(IEnumerable<SaleItem> before, IEnumerable<SaleLine> after)
    {
        static string Key(string name, string? options, string? notes) => $"{name}\u0001{options}\u0001{notes}";
        var had = before.GroupBy(i => Key(i.ProductName, i.Options, i.Notes)).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var added = new List<SaleItem>();
        foreach (var g in after.GroupBy(l => Key(l.Name, l.Options, l.Notes)))
        {
            var more = g.Sum(l => l.Quantity) - had.GetValueOrDefault(g.Key);
            if (more > 0)
            {
                var l = g.First();
                added.Add(new SaleItem { ProductName = l.Name, Quantity = more, Options = l.Options, Notes = l.Notes });
            }
        }
        return added;
    }

}
