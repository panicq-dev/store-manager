using System.Text.Json;

namespace StoreManager.Core.Data;

/// <summary>
/// Um grupo de escolhas na montagem do produto. Ex.: "Tamanho" (escolha 1), "Complementos grátis" (até 3),
/// "Adicionais" (pagos, cada um com seu preço).
/// </summary>
public sealed class OptionGroup
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Mínimo de escolhas (1 = obrigatório).</summary>
    public int Min { get; set; }
    /// <summary>Máximo de escolhas (0 = sem limite).</summary>
    public int Max { get; set; }
    /// <summary>Quantas escolhas saem de graça antes de começar a cobrar (ex.: 3 grátis, o resto pago).</summary>
    public int FreeCount { get; set; }
    public List<OptionItem> Items { get; set; } = [];

    /// <summary>Texto curto da regra, para mostrar na tela. Ex.: "Escolha 1", "Até 3 grátis".</summary>
    public string Rule
    {
        get
        {
            var parts = new List<string>();
            if (Min == 1 && Max == 1) parts.Add("Escolha 1");
            else if (Min > 0 && Max > 0) parts.Add($"Escolha de {Min} a {Max}");
            else if (Min > 0) parts.Add($"Escolha pelo menos {Min}");
            else if (Max > 0) parts.Add($"Até {Max}");
            else parts.Add("Quantos quiser");
            if (FreeCount > 0) parts.Add($"{FreeCount} grátis, depois cobra");
            if (Min == 0) parts.Add("opcional");
            return string.Join(" · ", parts);
        }
    }
}

public sealed class OptionItem
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Quanto soma ao preço (0 = grátis).</summary>
    public decimal Price { get; set; }
}

public static class ProductOptions
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static List<OptionGroup> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<OptionGroup>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Limpa grupos e itens vazios e devolve o JSON (ou null se não sobrar nada).</summary>
    public static string? Serialize(IEnumerable<OptionGroup> groups)
    {
        var clean = groups
            .Select(g => new OptionGroup
            {
                Name = g.Name.Trim(),
                Min = Math.Max(0, g.Min),
                Max = Math.Max(0, g.Max),
                FreeCount = Math.Max(0, g.FreeCount),
                Items = g.Items.Where(i => !string.IsNullOrWhiteSpace(i.Name))
                    .Select(i => new OptionItem { Name = i.Name.Trim(), Price = Math.Max(0, Math.Round(i.Price, 2)) }).ToList()
            })
            .Where(g => g.Name.Length > 0 && g.Items.Count > 0)
            .ToList();
        return clean.Count == 0 ? null : JsonSerializer.Serialize(clean, Json);
    }

    /// <summary>
    /// Preço extra das escolhas. <paramref name="chosen"/> traz, para cada grupo, os índices escolhidos na ordem
    /// em que foram tocados: os primeiros <see cref="OptionGroup.FreeCount"/> saem de graça.
    /// </summary>
    public static decimal Extra(IReadOnlyList<OptionGroup> groups, IReadOnlyList<IReadOnlyList<int>> chosen)
    {
        decimal total = 0;
        for (var g = 0; g < groups.Count && g < chosen.Count; g++)
            total += chosen[g].Select((index, order) => order < groups[g].FreeCount ? 0 : groups[g].Items[index].Price).Sum();
        return total;
    }

    /// <summary>O que falta escolher, ou null se está tudo certo.</summary>
    public static string? Problem(IReadOnlyList<OptionGroup> groups, IReadOnlyList<IReadOnlyList<int>> chosen)
    {
        for (var g = 0; g < groups.Count; g++)
        {
            var count = g < chosen.Count ? chosen[g].Count : 0;
            if (count < groups[g].Min)
                return groups[g].Min == 1 ? $"Escolha o {groups[g].Name.ToLower()}." : $"Escolha pelo menos {groups[g].Min} em {groups[g].Name}.";
            if (groups[g].Max > 0 && count > groups[g].Max)
                return $"Em {groups[g].Name}, dá para escolher até {groups[g].Max}.";
        }
        return null;
    }

    /// <summary>Resumo das escolhas para o pedido e a comanda. Ex.: "500 ml · Granola, Banana · Nutella".</summary>
    public static string Describe(IReadOnlyList<OptionGroup> groups, IReadOnlyList<IReadOnlyList<int>> chosen) =>
        string.Join(" · ", groups.Select((g, i) => i < chosen.Count ? string.Join(", ", chosen[i].Select(x => g.Items[x].Name)) : "")
            .Where(t => t.Length > 0));

    /// <summary>Modelo pronto de açaí, para começar rápido.</summary>
    public static List<OptionGroup> AcaiTemplate() =>
    [
        new() { Name = "Tamanho", Min = 1, Max = 1, Items = [new() { Name = "300 ml" }, new() { Name = "500 ml", Price = 6 }, new() { Name = "700 ml", Price = 11 }] },
        new() { Name = "Complementos grátis", Max = 3, Items =
            [new() { Name = "Granola" }, new() { Name = "Banana" }, new() { Name = "Leite em pó" }, new() { Name = "Paçoca" }, new() { Name = "Leite condensado" }, new() { Name = "Morango" }] },
        new() { Name = "Adicionais", Items = [new() { Name = "Nutella", Price = 5 }, new() { Name = "Kiwi", Price = 3 }, new() { Name = "Bis", Price = 3 }, new() { Name = "Ovomaltine", Price = 3 }] },
    ];

    /// <summary>Modelo pronto de pastel.</summary>
    public static List<OptionGroup> PastelTemplate() =>
    [
        new() { Name = "Sabor", Min = 1, Max = 1, Items = [new() { Name = "Carne" }, new() { Name = "Queijo" }, new() { Name = "Frango com catupiry", Price = 2 }, new() { Name = "Pizza" }] },
        new() { Name = "Adicionais", Items = [new() { Name = "Queijo extra", Price = 3 }, new() { Name = "Catupiry", Price = 3 }, new() { Name = "Bacon", Price = 4 }] },
    ];
}
