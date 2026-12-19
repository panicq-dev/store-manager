using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class AddonChoice : ObservableObject
{
    public required AddonDto Addon { get; init; }
    public required AddonGroupChoice Group { get; init; }
    [ObservableProperty] private int _quantity;

    partial void OnQuantityChanged(int value) => Group.Owner.Recalculate();

    [RelayCommand]
    private void Increment()
    {
        if (Group.Group.MaxSelect > 0 && Group.Selected >= Group.Group.MaxSelect) return;
        Quantity++;
    }

    [RelayCommand]
    private void Decrement()
    {
        if (Quantity > 0) Quantity--;
    }
}

public sealed partial class AddonGroupChoice : ObservableObject
{
    public required AddonGroupDto Group { get; init; }
    public required AddItemViewModel Owner { get; init; }
    public ObservableCollection<AddonChoice> Addons { get; } = [];
    public int Selected => Addons.Sum(a => a.Quantity);

    public string Rule
    {
        get
        {
            var parts = new List<string>();
            if (Group.MinSelect > 0) parts.Add($"mínimo {Group.MinSelect}");
            if (Group.MaxSelect > 0) parts.Add($"máximo {Group.MaxSelect}");
            if (Group.FreeQuantity > 0) parts.Add($"{Group.FreeQuantity} grátis");
            return parts.Count == 0 ? "opcional" : string.Join(" · ", parts);
        }
    }

    public void Notify() => OnPropertyChanged(nameof(Selected));
}

/// <summary>Montagem do item: tamanho, complementos (com mínimo/máximo/grátis), quantidade ou peso e observação.</summary>
public sealed partial class AddItemViewModel : ObservableObject
{
    public AddItemViewModel(ProductDto product, IReadOnlyList<AddonGroupDto> allGroups)
    {
        Product = product;
        Sizes = product.Sizes;
        _selectedSize = Sizes.FirstOrDefault();
        _quantity = product.SoldByWeight ? 0 : 1;
        foreach (var gid in product.AddonGroupIds)
        {
            var g = allGroups.FirstOrDefault(x => x.Id == gid);
            if (g is null || !g.Active) continue;
            var choice = new AddonGroupChoice { Group = g, Owner = this };
            foreach (var a in g.Addons.Where(a => a.Active))
                choice.Addons.Add(new AddonChoice { Addon = a, Group = choice });
            Groups.Add(choice);
        }
        Recalculate();
    }

    public ProductDto Product { get; }
    public IReadOnlyList<ProductSizeDto> Sizes { get; }
    public bool HasSizes => Sizes.Count > 0;
    public ObservableCollection<AddonGroupChoice> Groups { get; } = [];
    public string QuantityLabel => Product.SoldByWeight ? "Peso (kg)" : "Quantidade";

    [ObservableProperty] private ProductSizeDto? _selectedSize;
    [ObservableProperty] private decimal _quantity;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private decimal _total;
    [ObservableProperty] private string? _error;

    partial void OnSelectedSizeChanged(ProductSizeDto? value) => Recalculate();
    partial void OnQuantityChanged(decimal value) => Recalculate();

    public decimal UnitPrice => SelectedSize?.Price ?? Product.Price;

    /// <summary>Calcula o preço como a API: complementos grátis primeiro nos mais caros.</summary>
    public IReadOnlyList<OrderItemAddonDto> PricedAddons()
    {
        var result = new List<OrderItemAddonDto>();
        foreach (var g in Groups)
        {
            var free = g.Group.FreeQuantity;
            foreach (var a in g.Addons.Where(a => a.Quantity > 0).OrderByDescending(a => a.Addon.Price))
            {
                var freeHere = Math.Min(free, a.Quantity);
                free -= freeHere;
                if (freeHere > 0) result.Add(new OrderItemAddonDto(a.Addon.Id, a.Addon.Name, 0, freeHere));
                if (a.Quantity - freeHere > 0) result.Add(new OrderItemAddonDto(a.Addon.Id, a.Addon.Name, a.Addon.Price, a.Quantity - freeHere));
            }
        }
        return result;
    }

    public void Recalculate()
    {
        foreach (var g in Groups) g.Notify();
        var addons = PricedAddons().Sum(a => a.UnitPrice * a.Quantity);
        Total = Math.Round((UnitPrice + addons) * Quantity, 2);
    }

    public bool Validate()
    {
        Error = null;
        if (HasSizes && SelectedSize is null) Error = "Escolha o tamanho.";
        else if (Quantity <= 0) Error = Product.SoldByWeight ? "Informe o peso." : "Informe a quantidade.";
        else if (!Product.SoldByWeight && Quantity != Math.Floor(Quantity)) Error = "Quantidade deve ser inteira.";
        else
        {
            foreach (var g in Groups)
            {
                if (g.Selected < g.Group.MinSelect) { Error = $"Escolha pelo menos {g.Group.MinSelect} em \"{g.Group.Name}\"."; break; }
                if (g.Group.MaxSelect > 0 && g.Selected > g.Group.MaxSelect) { Error = $"Máximo de {g.Group.MaxSelect} em \"{g.Group.Name}\"."; break; }
            }
        }
        return Error is null;
    }

    public OrderItemInput ToInput() => new(
        Product.Id, Quantity, SelectedSize?.Id, string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim(),
        Groups.SelectMany(g => g.Addons).Where(a => a.Quantity > 0).Select(a => new OrderItemAddonInput(a.Addon.Id, a.Quantity)).ToList(),
        Guid.CreateVersion7());

    /// <summary>Item calculado localmente, usado nas vendas offline.</summary>
    public OrderItemDto ToLocalItem(Guid id) => new(
        id, Product.Id, SelectedSize?.Id, SelectedSize is null ? Product.Name : $"{Product.Name} {SelectedSize.Name}",
        Quantity, UnitPrice, Total, string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim(),
        Domain.Enums.OrderItemStatus.Pendente, Product.PrintSector, PricedAddons());
}
