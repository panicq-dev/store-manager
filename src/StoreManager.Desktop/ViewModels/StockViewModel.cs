using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class PurchaseRow : ObservableObject
{
    [ObservableProperty] private StockItemDto? _stockItem;
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private decimal _unitCost;

    partial void OnStockItemChanged(StockItemDto? value)
    {
        if (value is not null && UnitCost == 0) UnitCost = value.AverageCost;
    }
}

/// <summary>Estoque: insumos e mercadorias, inventário, perdas, compras com custo médio e fornecedores.</summary>
public sealed partial class StockViewModel(ApiClient api, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Estoque";

    public ObservableCollection<StockItemDto> Items { get; } = [];
    public ObservableCollection<StockMovementDto> Movements { get; } = [];
    public ObservableCollection<PurchaseDto> Purchases { get; } = [];
    public ObservableCollection<SupplierDto> Suppliers { get; } = [];
    public ObservableCollection<PurchaseRow> PurchaseRows { get; } = [];
    public IReadOnlyList<Option<MeasureUnit>> Units { get; } = Options.Of<MeasureUnit>();
    public IReadOnlyList<Option<PaymentMethod>> PaymentMethods { get; } = Options.Of<PaymentMethod>().Where(p => p.Value != PaymentMethod.Fiado).ToList();

    [ObservableProperty] private bool _onlyBelowMinimum;
    [ObservableProperty] private decimal _totalStockValue;

    // Item
    [ObservableProperty] private StockItemDto? _selectedItem;
    [ObservableProperty] private bool _editingItem;
    [ObservableProperty] private string _itemName = string.Empty;
    [ObservableProperty] private Option<MeasureUnit>? _itemUnit;
    [ObservableProperty] private decimal _itemMinimum;
    [ObservableProperty] private decimal _itemCost;
    [ObservableProperty] private decimal _itemInitialQuantity;
    [ObservableProperty] private SupplierDto? _itemSupplier;
    [ObservableProperty] private bool _itemActive = true;

    // Ajuste
    [ObservableProperty] private decimal _adjustQuantity;
    [ObservableProperty] private decimal _adjustCost;
    [ObservableProperty] private string? _adjustReason;

    // Movimentações
    [ObservableProperty] private DateTime _movementsFrom = DateTime.Today.AddDays(-7);
    [ObservableProperty] private DateTime _movementsTo = DateTime.Today;

    // Compra
    [ObservableProperty] private SupplierDto? _purchaseSupplier;
    [ObservableProperty] private string? _purchaseInvoice;
    [ObservableProperty] private DateTime _purchaseDate = DateTime.Today;
    [ObservableProperty] private DateTime _purchaseDueDate = DateTime.Today;
    [ObservableProperty] private bool _purchaseRegisterExpense = true;
    [ObservableProperty] private bool _purchasePaid;
    [ObservableProperty] private Option<PaymentMethod>? _purchaseMethod;
    [ObservableProperty] private PurchaseRow? _selectedPurchaseRow;
    [ObservableProperty] private decimal _purchaseTotal;

    // Fornecedor
    [ObservableProperty] private SupplierDto? _selectedSupplier;
    [ObservableProperty] private string _supplierName = string.Empty;
    [ObservableProperty] private string? _supplierDocument;
    [ObservableProperty] private string? _supplierPhone;
    [ObservableProperty] private string? _supplierEmail;
    [ObservableProperty] private string? _supplierNotes;

    public override Task LoadAsync() => RunAsync(async () =>
    {
        await LoadItemsAsync();
        Suppliers.Clear();
        foreach (var s in await api.GetAsync<List<SupplierDto>>("/api/suppliers")) Suppliers.Add(s);
        await LoadMovementsCoreAsync();
        Purchases.Clear();
        foreach (var p in await api.GetAsync<List<PurchaseDto>>("/api/purchases")) Purchases.Add(p);
        PurchaseMethod ??= PaymentMethods[0];
    });

    private async Task LoadItemsAsync()
    {
        var items = await api.GetAsync<List<StockItemDto>>($"/api/stock/items?includeInactive=true&belowMinimum={OnlyBelowMinimum.ToString().ToLowerInvariant()}");
        Items.Clear();
        foreach (var i in items) Items.Add(i);
        TotalStockValue = items.Where(i => i.Active).Sum(i => i.StockValue);
    }

    partial void OnOnlyBelowMinimumChanged(bool value) => _ = RunAsync(LoadItemsAsync);

    partial void OnSelectedItemChanged(StockItemDto? value)
    {
        if (value is not null) EditItem(value);
    }

    [RelayCommand]
    private void NewItem()
    {
        SelectedItem = null;
        EditItem(null);
    }

    private void EditItem(StockItemDto? i)
    {
        EditingItem = true;
        ItemName = i?.Name ?? string.Empty;
        ItemUnit = Units.First(u => u.Value == (i?.Unit ?? MeasureUnit.Unidade));
        ItemMinimum = i?.MinimumQuantity ?? 0;
        ItemCost = i?.AverageCost ?? 0;
        ItemInitialQuantity = 0;
        ItemSupplier = Suppliers.FirstOrDefault(s => s.Id == i?.DefaultSupplierId);
        ItemActive = i?.Active ?? true;
        AdjustQuantity = 0;
        AdjustCost = i?.AverageCost ?? 0;
        AdjustReason = null;
    }

    [RelayCommand]
    private Task SaveItemAsync() => RunAsync(async () =>
    {
        var request = new StockItemUpsertRequest(ItemName, ItemUnit?.Value ?? MeasureUnit.Unidade, ItemMinimum, ItemCost,
            ItemSupplier?.Id, ItemActive, SelectedItem is null && ItemInitialQuantity > 0 ? ItemInitialQuantity : null);
        var saved = SelectedItem is { } s
            ? await api.PutAsync<StockItemDto>($"/api/stock/items/{s.Id}", request)
            : await api.PostAsync<StockItemDto>("/api/stock/items", request);
        await LoadItemsAsync();
        SelectedItem = Items.FirstOrDefault(i => i.Id == saved.Id);
    }, "Item salvo.");

    [RelayCommand] private Task EntryAsync() => AdjustAsync(StockMovementType.Entrada);
    [RelayCommand] private Task LossAsync() => AdjustAsync(StockMovementType.Perda);
    [RelayCommand] private Task CountAsync() => AdjustAsync(StockMovementType.Ajuste);
    [RelayCommand] private Task ProductionAsync() => AdjustAsync(StockMovementType.Producao);

    private Task AdjustAsync(StockMovementType type)
    {
        if (SelectedItem is not { } item)
        {
            Dialogs.Error("Selecione um item.");
            return Task.CompletedTask;
        }
        return RunAsync(async () =>
        {
            await api.PostAsync<StockItemDto>($"/api/stock/items/{item.Id}/adjust",
                new StockAdjustRequest(type, AdjustQuantity, type == StockMovementType.Entrada ? AdjustCost : null, AdjustReason));
            await LoadItemsAsync();
            await LoadMovementsCoreAsync();
            SelectedItem = Items.FirstOrDefault(i => i.Id == item.Id);
        }, $"{Converters.Labels.Of(type)} registrada.");
    }

    [RelayCommand]
    private Task LoadMovementsAsync() => RunAsync(LoadMovementsCoreAsync);

    private async Task LoadMovementsCoreAsync()
    {
        var list = await api.GetAsync<List<StockMovementDto>>(
            $"/api/stock/movements?from={DateOnly.FromDateTime(MovementsFrom):yyyy-MM-dd}&to={DateOnly.FromDateTime(MovementsTo):yyyy-MM-dd}");
        Movements.Clear();
        foreach (var m in list) Movements.Add(m);
    }

    // ---------- Compras ----------
    [RelayCommand]
    private void AddPurchaseRow()
    {
        var row = new PurchaseRow();
        row.PropertyChanged += (_, _) => PurchaseTotal = PurchaseRows.Sum(r => r.Quantity * r.UnitCost);
        PurchaseRows.Add(row);
    }

    [RelayCommand]
    private void RemovePurchaseRow()
    {
        if (SelectedPurchaseRow is null) return;
        PurchaseRows.Remove(SelectedPurchaseRow);
        PurchaseTotal = PurchaseRows.Sum(r => r.Quantity * r.UnitCost);
    }

    [RelayCommand]
    private Task SavePurchaseAsync() => RunAsync(async () =>
    {
        var rows = PurchaseRows.Where(r => r.StockItem is not null && r.Quantity > 0).ToList();
        if (rows.Count == 0) throw new InvalidOperationException("Inclua ao menos um item na compra.");
        await api.PostAsync<PurchaseDto>("/api/purchases", new PurchaseCreateRequest(
            PurchaseSupplier?.Id, PurchaseInvoice, DateOnly.FromDateTime(PurchaseDate), null,
            rows.Select(r => new PurchaseItemInput(r.StockItem!.Id, r.Quantity, r.UnitCost)).ToList(),
            PurchaseRegisterExpense, DateOnly.FromDateTime(PurchaseDueDate), PurchasePaid, PurchaseMethod?.Value));
        PurchaseRows.Clear();
        PurchaseInvoice = null;
        PurchaseTotal = 0;
        await LoadAsync();
    }, "Compra lançada: estoque e custo médio atualizados.");

    // ---------- Fornecedores ----------
    partial void OnSelectedSupplierChanged(SupplierDto? value)
    {
        SupplierName = value?.Name ?? string.Empty;
        SupplierDocument = value?.Document;
        SupplierPhone = value?.Phone;
        SupplierEmail = value?.Email;
        SupplierNotes = value?.Notes;
    }

    [RelayCommand]
    private void NewSupplier() => SelectedSupplier = null;

    [RelayCommand]
    private Task SaveSupplierAsync() => RunAsync(async () =>
    {
        var request = new SupplierUpsertRequest(SupplierName, SupplierDocument, SupplierPhone, SupplierEmail, SupplierNotes);
        if (SelectedSupplier is { } s) await api.PutAsync<SupplierDto>($"/api/suppliers/{s.Id}", request);
        else await api.PostAsync<SupplierDto>("/api/suppliers", request);
        Suppliers.Clear();
        foreach (var x in await api.GetAsync<List<SupplierDto>>("/api/suppliers")) Suppliers.Add(x);
    }, "Fornecedor salvo.");
}
