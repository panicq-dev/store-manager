using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class SizeRow : ObservableObject
{
    public Guid? Id { get; init; }
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private decimal _price;
    [ObservableProperty] private decimal _recipeFactor = 1;
}

public sealed partial class RecipeRow : ObservableObject
{
    [ObservableProperty] private StockItemDto? _stockItem;
    [ObservableProperty] private decimal _quantity;
    /// <summary>Vazio = vale para todos os tamanhos (multiplicado pelo fator).</summary>
    [ObservableProperty] private string? _sizeName;
}

public sealed partial class GroupCheck : ObservableObject
{
    public required AddonGroupDto Group { get; init; }
    [ObservableProperty] private bool _isChecked;
}

public sealed partial class AddonRow : ObservableObject
{
    public Guid? Id { get; init; }
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private decimal _price;
    [ObservableProperty] private bool _active = true;
    [ObservableProperty] private StockItemDto? _stockItem;
    [ObservableProperty] private decimal _stockQuantity;
}

/// <summary>Cardápio: produtos (tamanhos, ficha técnica, complementos), categorias e grupos de complementos.</summary>
public sealed partial class ProductsViewModel(ApiClient api, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Cardápio";

    public ObservableCollection<ProductDto> Products { get; } = [];
    public ObservableCollection<CategoryDto> Categories { get; } = [];
    public ObservableCollection<AddonGroupDto> AddonGroups { get; } = [];
    public ObservableCollection<StockItemDto> StockItems { get; } = [];
    public IReadOnlyList<Option<PrintSector>> Sectors { get; } = Options.Of<PrintSector>();

    // ---------- Produto ----------
    [ObservableProperty] private ProductDto? _selectedProduct;
    [ObservableProperty] private bool _editingProduct;
    [ObservableProperty] private Guid? _productId;
    [ObservableProperty] private string _productName = string.Empty;
    [ObservableProperty] private string? _productDescription;
    [ObservableProperty] private string? _productCode;
    [ObservableProperty] private string? _productBarcode;
    [ObservableProperty] private CategoryDto? _productCategory;
    [ObservableProperty] private decimal _productPrice;
    [ObservableProperty] private bool _productSoldByWeight;
    [ObservableProperty] private Option<PrintSector>? _productSector;
    [ObservableProperty] private bool _productActive = true;
    [ObservableProperty] private bool _productFeatured;
    [ObservableProperty] private int _productSortOrder;
    [ObservableProperty] private string? _productFilter;
    public ObservableCollection<SizeRow> Sizes { get; } = [];
    public ObservableCollection<RecipeRow> Recipe { get; } = [];
    public ObservableCollection<GroupCheck> GroupChecks { get; } = [];
    [ObservableProperty] private SizeRow? _selectedSize;
    [ObservableProperty] private RecipeRow? _selectedRecipe;
    [ObservableProperty] private string _recipeCostText = string.Empty;

    // ---------- Categoria ----------
    [ObservableProperty] private CategoryDto? _selectedCategory;
    [ObservableProperty] private string _categoryName = string.Empty;
    [ObservableProperty] private int _categorySortOrder;
    [ObservableProperty] private string? _categoryColor;
    [ObservableProperty] private bool _categoryActive = true;

    // ---------- Grupo de complementos ----------
    [ObservableProperty] private AddonGroupDto? _selectedGroup;
    [ObservableProperty] private bool _editingGroup;
    [ObservableProperty] private string _groupName = string.Empty;
    [ObservableProperty] private int _groupMin;
    [ObservableProperty] private int _groupMax;
    [ObservableProperty] private int _groupFree;
    [ObservableProperty] private bool _groupActive = true;
    public ObservableCollection<AddonRow> GroupAddons { get; } = [];
    [ObservableProperty] private AddonRow? _selectedAddon;

    private List<ProductDto> _allProducts = [];

    public override Task LoadAsync() => RunAsync(async () =>
    {
        var categories = await api.GetAsync<List<CategoryDto>>("/api/categories?includeInactive=true");
        var groups = await api.GetAsync<List<AddonGroupDto>>("/api/addon-groups");
        var stock = await api.GetAsync<List<StockItemDto>>("/api/stock/items");
        _allProducts = await api.GetAsync<List<ProductDto>>("/api/products?includeInactive=true");

        Categories.Clear();
        foreach (var c in categories) Categories.Add(c);
        AddonGroups.Clear();
        foreach (var g in groups) AddonGroups.Add(g);
        StockItems.Clear();
        foreach (var s in stock) StockItems.Add(s);
        FilterProducts();
    });

    partial void OnProductFilterChanged(string? value) => FilterProducts();

    private void FilterProducts()
    {
        Products.Clear();
        foreach (var p in _allProducts.Where(p => string.IsNullOrWhiteSpace(ProductFilter)
                     || p.Name.Contains(ProductFilter, StringComparison.CurrentCultureIgnoreCase)
                     || (p.CategoryName ?? "").Contains(ProductFilter, StringComparison.CurrentCultureIgnoreCase)))
            Products.Add(p);
    }

    partial void OnSelectedProductChanged(ProductDto? value)
    {
        if (value is not null) EditProduct(value);
    }

    [RelayCommand]
    private void NewProduct()
    {
        SelectedProduct = null;
        EditProduct(null);
    }

    private void EditProduct(ProductDto? p)
    {
        EditingProduct = true;
        ProductId = p?.Id;
        ProductName = p?.Name ?? string.Empty;
        ProductDescription = p?.Description;
        ProductCode = p?.Code;
        ProductBarcode = p?.Barcode;
        var category = Categories.FirstOrDefault(c => c.Id == p?.CategoryId) ?? Categories.FirstOrDefault();
        ProductCategory = category;
        // Depois de recarregar a lista, a caixa de categoria se limpa sozinha; reaplica quando a tela terminar de atualizar.
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (ProductId == p?.Id) ProductCategory = category;
        }, System.Windows.Threading.DispatcherPriority.Background);
        ProductPrice = Math.Round(p?.Price ?? 0, 2);
        ProductSoldByWeight = p?.SoldByWeight ?? false;
        ProductSector = Sectors.First(s => s.Value == (p?.PrintSector ?? PrintSector.Cozinha));
        ProductActive = p?.Active ?? true;
        ProductFeatured = p?.Featured ?? false;
        ProductSortOrder = p?.SortOrder ?? 0;

        Sizes.Clear();
        foreach (var s in p?.Sizes ?? [])
            Sizes.Add(new SizeRow { Id = s.Id, Name = s.Name, Price = Math.Round(s.Price, 2), RecipeFactor = s.RecipeFactor });
        Recipe.Clear();
        foreach (var r in p?.Recipe ?? [])
            Recipe.Add(new RecipeRow { StockItem = StockItems.FirstOrDefault(s => s.Id == r.StockItemId), Quantity = r.Quantity, SizeName = r.SizeName });
        GroupChecks.Clear();
        foreach (var g in AddonGroups.Where(g => g.Active))
            GroupChecks.Add(new GroupCheck { Group = g, IsChecked = p?.AddonGroupIds.Contains(g.Id) == true });
        RecipeCostText = p is null ? string.Empty
            : p.Sizes.Count > 0
                ? "Custo estimado: " + string.Join(" · ", p.Sizes.Select(s => $"{s.Name} {s.EstimatedCost:C} ({Margin(s.Price, s.EstimatedCost)})"))
                : $"Custo estimado: {p.EstimatedCost:C} ({Margin(p.Price, p.EstimatedCost)})";
    }

    private static string Margin(decimal price, decimal cost) =>
        price <= 0 ? "sem preço" : $"margem {(price - cost) / price * 100:N0}%";

    [RelayCommand] private void AddSize() => Sizes.Add(new SizeRow { Name = "Novo", RecipeFactor = 1 });
    [RelayCommand] private void RemoveSize() { if (SelectedSize is not null) Sizes.Remove(SelectedSize); }
    [RelayCommand] private void AddRecipe() => Recipe.Add(new RecipeRow { StockItem = StockItems.FirstOrDefault(), Quantity = 1 });
    [RelayCommand] private void RemoveRecipe() { if (SelectedRecipe is not null) Recipe.Remove(SelectedRecipe); }

    [RelayCommand]
    private Task SaveProductAsync()
    {
        if (ProductCategory is null)
        {
            Dialogs.Error("Cadastre uma categoria antes (aba Categorias).");
            return Task.CompletedTask;
        }
        var request = new ProductUpsertRequest(
            ProductName, ProductDescription, ProductCode, ProductBarcode, ProductCategory.Id, ProductPrice, ProductSoldByWeight,
            ProductSector?.Value ?? PrintSector.Cozinha, ProductActive, ProductFeatured, ProductSortOrder,
            Sizes.Select((s, i) => new ProductSizeInput(s.Id, s.Name, s.Price, s.RecipeFactor, i)).ToList(),
            Recipe.Where(r => r.StockItem is not null && r.Quantity > 0)
                .Select(r => new RecipeItemInput(r.StockItem!.Id, r.Quantity, string.IsNullOrWhiteSpace(r.SizeName) ? null : r.SizeName)).ToList(),
            GroupChecks.Where(g => g.IsChecked).Select(g => g.Group.Id).ToList());

        return RunAsync(async () =>
        {
            var saved = ProductId is { } id
                ? await api.PutAsync<ProductDto>($"/api/products/{id}", request)
                : await api.PostAsync<ProductDto>("/api/products", request);
            await LoadAsync();
            SelectedProduct = Products.FirstOrDefault(p => p.Id == saved.Id);
        }, "Produto salvo.");
    }

    [RelayCommand]
    private async Task DeactivateProductAsync()
    {
        if (ProductId is not { } id || !Dialogs.Confirm($"Desativar \"{ProductName}\"? Ele some do PDV, mas fica no histórico.")) return;
        await RunAsync(async () =>
        {
            await api.SendAsync(System.Net.Http.HttpMethod.Delete, $"/api/products/{id}");
            EditingProduct = false;
            await LoadAsync();
        }, "Produto desativado.");
    }

    // ---------- Categorias ----------
    partial void OnSelectedCategoryChanged(CategoryDto? value)
    {
        CategoryName = value?.Name ?? string.Empty;
        CategorySortOrder = value?.SortOrder ?? Categories.Count;
        CategoryColor = value?.Color;
        CategoryActive = value?.Active ?? true;
    }

    [RelayCommand]
    private void NewCategory()
    {
        SelectedCategory = null;
        CategoryName = string.Empty;
        CategorySortOrder = Categories.Count;
    }

    [RelayCommand]
    private Task SaveCategoryAsync() => RunAsync(async () =>
    {
        var request = new CategoryUpsertRequest(CategoryName, CategorySortOrder, CategoryColor, CategoryActive);
        if (SelectedCategory is { } c) await api.PutAsync<CategoryDto>($"/api/categories/{c.Id}", request);
        else await api.PostAsync<CategoryDto>("/api/categories", request);
        await LoadAsync();
    }, "Categoria salva.");

    [RelayCommand]
    private async Task DeleteCategoryAsync()
    {
        if (SelectedCategory is not { } c || !Dialogs.Confirm($"Excluir a categoria \"{c.Name}\"? Se tiver produtos, ela só será desativada.")) return;
        await RunAsync(async () =>
        {
            await api.SendAsync(System.Net.Http.HttpMethod.Delete, $"/api/categories/{c.Id}");
            await LoadAsync();
        });
    }

    // ---------- Complementos ----------
    partial void OnSelectedGroupChanged(AddonGroupDto? value)
    {
        if (value is not null) EditGroup(value);
    }

    [RelayCommand]
    private void NewGroup()
    {
        SelectedGroup = null;
        EditGroup(null);
    }

    private void EditGroup(AddonGroupDto? g)
    {
        EditingGroup = true;
        GroupName = g?.Name ?? string.Empty;
        GroupMin = g?.MinSelect ?? 0;
        GroupMax = g?.MaxSelect ?? 0;
        GroupFree = g?.FreeQuantity ?? 0;
        GroupActive = g?.Active ?? true;
        GroupAddons.Clear();
        foreach (var a in g?.Addons.Where(a => a.Active) ?? [])
            GroupAddons.Add(new AddonRow
            {
                Id = a.Id, Name = a.Name, Price = Math.Round(a.Price, 2), Active = a.Active,
                StockItem = StockItems.FirstOrDefault(s => s.Id == a.StockItemId), StockQuantity = a.StockQuantity
            });
    }

    [RelayCommand] private void AddAddon() => GroupAddons.Add(new AddonRow { Name = "Novo complemento" });
    [RelayCommand] private void RemoveAddon() { if (SelectedAddon is not null) GroupAddons.Remove(SelectedAddon); }

    [RelayCommand]
    private Task SaveGroupAsync() => RunAsync(async () =>
    {
        var request = new AddonGroupUpsertRequest(GroupName, GroupMin, GroupMax, GroupFree, GroupActive,
            GroupAddons.Select((a, i) => new AddonInput(a.Id, a.Name, a.Price, a.Active, i, a.StockItem?.Id, a.StockQuantity)).ToList());
        var saved = SelectedGroup is { } g
            ? await api.PutAsync<AddonGroupDto>($"/api/addon-groups/{g.Id}", request)
            : await api.PostAsync<AddonGroupDto>("/api/addon-groups", request);
        await LoadAsync();
        SelectedGroup = AddonGroups.FirstOrDefault(x => x.Id == saved.Id);
    }, "Grupo salvo.");
}
