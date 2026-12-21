using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using StoreManager.Core.Data;

namespace StoreManager.Desktop.ViewModels;

// ---------- Montar o item na venda (ex.: açaí 500 ml com granola e Nutella) ----------

/// <summary>Uma opção que dá para tocar (ex.: "Granola", "Nutella +R$ 5").</summary>
public sealed partial class BuildChoice(BuildGroup group, int index, OptionItem item) : ObservableObject
{
    public BuildGroup Group { get; } = group;
    public int Index { get; } = index;
    public string Name { get; } = item.Name;
    public decimal Price { get; } = item.Price;

    [ObservableProperty] private bool _isChosen;
    [ObservableProperty] private bool _canChoose = true;
    [ObservableProperty] private string _priceText = string.Empty;
    [ObservableProperty] private bool _isFree;
}

/// <summary>Um grupo na tela de montar (ex.: "Complementos grátis · 2 de 3").</summary>
public sealed partial class BuildGroup : ObservableObject
{
    public BuildGroup(OptionGroup source, decimal basePrice)
    {
        Source = source;
        _basePrice = basePrice;
        Items = source.Items.Select((item, i) => new BuildChoice(this, i, item)).ToList();
        Refresh();
    }

    private readonly decimal _basePrice;
    /// <summary>Escolha 1 obrigatória (ex.: tamanho): mostra o preço final, e não "+R$" ou "grátis".</summary>
    private bool ShowsFinalPrice => Source.Max == 1 && Source.Min >= 1;

    public OptionGroup Source { get; }
    public List<BuildChoice> Items { get; }
    /// <summary>Índices escolhidos, na ordem em que foram tocados (os primeiros saem grátis).</summary>
    public List<int> Chosen { get; } = [];
    public string Name => Source.Name;
    public string Rule => Source.Rule;
    public bool Required => Source.Min > 0;

    [ObservableProperty] private string _counter = string.Empty;
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private bool _isMissing;

    /// <summary>Toque numa opção: escolhe ou tira, respeitando o limite do grupo.</summary>
    public void Toggle(BuildChoice choice)
    {
        if (Chosen.Contains(choice.Index))
        {
            // Em "escolha 1" obrigatório, tocar de novo não deixa o grupo vazio.
            if (!(Source.Max == 1 && Source.Min >= 1)) Chosen.Remove(choice.Index);
        }
        else if (Source.Max == 1)
        {
            Chosen.Clear();
            Chosen.Add(choice.Index);
        }
        else if (Source.Max == 0 || Chosen.Count < Source.Max)
            Chosen.Add(choice.Index);
        Refresh();
    }

    private void Refresh()
    {
        var count = Chosen.Count;
        var full = Source.Max > 1 && count >= Source.Max;
        foreach (var item in Items)
        {
            item.IsChosen = Chosen.Contains(item.Index);
            item.CanChoose = item.IsChosen || !full;
            // Grátis se não tem preço, ou se ainda cabe nos grátis do grupo.
            var position = item.IsChosen ? Chosen.IndexOf(item.Index) : count;
            item.IsFree = item.Price == 0 || position < Source.FreeCount;
            if (ShowsFinalPrice)
            {
                item.IsFree = false;
                item.PriceText = (_basePrice + item.Price).ToString("C");
            }
            else item.PriceText = item.IsFree ? "grátis" : $"+ {item.Price:C}";
        }
        var parts = new List<string>();
        if (Source.Max > 1) parts.Add($"{count} de {Source.Max}");
        else if (Source.Max == 0 && count > 0) parts.Add(count == 1 ? "1 escolhido" : $"{count} escolhidos");
        if (Source.FreeCount > 0)
        {
            var left = Math.Max(0, Source.FreeCount - count);
            parts.Add(left == 0 ? "grátis acabaram" : left == 1 ? "falta 1 grátis" : $"faltam {left} grátis");
        }
        Counter = string.Join(" · ", parts);
        IsMissing = count < Source.Min;
        IsDone = Source.Min > 0 && !IsMissing;
    }
}

// ---------- Configurar a montagem no cadastro do produto ----------

public enum GroupKind
{
    /// <summary>Escolhe só 1 (tamanho, sabor).</summary>
    One,
    /// <summary>Vários, até um limite.</summary>
    UpTo,
    /// <summary>Quantos quiser.</summary>
    Any
}

public sealed partial class EditItem : ObservableObject
{
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _price = string.Empty;
}

public sealed partial class EditGroup : ObservableObject
{
    public ObservableCollection<EditItem> Items { get; } = [];

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMulti), nameof(HasLimit))]
    private GroupKind _kind = GroupKind.Any;
    [ObservableProperty] private bool _required;
    [ObservableProperty] private string _max = "3";
    [ObservableProperty] private string _free = "0";

    public bool IsMulti => Kind != GroupKind.One;
    public bool HasLimit => Kind == GroupKind.UpTo;

    public static EditGroup From(OptionGroup g)
    {
        var e = new EditGroup
        {
            Name = g.Name,
            Kind = g.Max == 1 ? GroupKind.One : g.Max > 1 ? GroupKind.UpTo : GroupKind.Any,
            Required = g.Min > 0,
            Max = g.Max > 1 ? g.Max.ToString() : "3",
            Free = g.FreeCount.ToString()
        };
        foreach (var i in g.Items) e.Items.Add(new EditItem { Name = i.Name, Price = i.Price == 0 ? string.Empty : i.Price.ToString("0.00") });
        return e;
    }

    /// <summary>Converte de volta; devolve a mensagem do que está errado, se houver.</summary>
    public OptionGroup ToGroup(out string? problem)
    {
        problem = null;
        var g = new OptionGroup { Name = Name.Trim() };
        switch (Kind)
        {
            case GroupKind.One:
                g.Max = 1;
                break;
            case GroupKind.UpTo:
                if (!int.TryParse(Max.Trim(), out var max) || max < 1) problem = $"Em \"{g.Name}\", diga até quantas opções dá para escolher.";
                else g.Max = max;
                break;
        }
        g.Min = Required ? 1 : 0;
        if (Kind != GroupKind.One && !string.IsNullOrWhiteSpace(Free))
        {
            if (!int.TryParse(Free.Trim(), out var free) || free < 0) problem ??= $"Em \"{g.Name}\", o número de grátis está errado.";
            else g.FreeCount = free;
        }
        foreach (var item in Items.Where(i => !string.IsNullOrWhiteSpace(i.Name)))
        {
            var text = item.Price.Replace("R$", "").Replace("+", "").Trim();
            decimal price = 0;
            if (text.Length > 0 && (!decimal.TryParse(text, out price) || price < 0))
                problem ??= $"O preço de \"{item.Name.Trim()}\" está errado. Use números, ex.: 3 ou 2,50.";
            g.Items.Add(new OptionItem { Name = item.Name.Trim(), Price = price });
        }
        if (g.Name.Length == 0 && g.Items.Count > 0) problem ??= "Dê um nome para cada grupo (ex.: Tamanho, Complementos).";
        return g;
    }
}
