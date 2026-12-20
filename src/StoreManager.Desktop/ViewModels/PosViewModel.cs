using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.Views.Dialogs;
using StoreManager.Domain.Enums;
using StoreManager.Domain.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed record LocalPayment(PaymentMethod Method, decimal Amount, decimal Tendered, decimal Change);

/// <summary>PDV e comandas: pedidos abertos, cardápio em botões, itens, pagamentos e impressão.
/// Sem internet, faz venda rápida de balcão com o cardápio em cache e envia depois.</summary>
public sealed partial class PosViewModel : PageViewModel
{
    private readonly ApiClient _api;
    private readonly LocalCache _cache;
    private readonly SessionService _session;
    private readonly SyncService _sync;
    private readonly PrinterService _printer;
    private readonly LocalSettingsStore _settings;
    private readonly DispatcherTimer _refreshTimer;
    private CatalogResponse? _catalog;

    public PosViewModel(ApiClient api, LocalCache cache, SessionService session, SyncService sync, PrinterService printer,
        LocalSettingsStore settings, IDialogService dialogs) : base(dialogs)
    {
        _api = api;
        _cache = cache;
        _session = session;
        _sync = sync;
        _printer = printer;
        _settings = settings;
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _refreshTimer.Tick += async (_, _) => await RefreshOpenOrdersAsync(silent: true);
    }

    public override string Title => "PDV e comandas";

    public ObservableCollection<CategoryDto> Categories { get; } = [];
    public ObservableCollection<ProductDto> VisibleProducts { get; } = [];
    public ObservableCollection<OrderDto> OpenOrders { get; } = [];
    public ObservableCollection<OrderItemDto> CurrentItems { get; } = [];
    public ObservableCollection<LocalPayment> DraftPayments { get; } = [];

    [ObservableProperty] private CategoryDto? _selectedCategory;
    [ObservableProperty] private string? _searchText;
    [ObservableProperty] private OrderDto? _selectedOrder;
    [ObservableProperty] private OrderItemDto? _selectedItem;
    [ObservableProperty] private bool _isOffline;
    [ObservableProperty] private string _orderHeader = "Venda rápida (balcão)";
    [ObservableProperty] private decimal _subtotal;
    [ObservableProperty] private decimal _discount;
    [ObservableProperty] private decimal _serviceFee;
    [ObservableProperty] private decimal _deliveryFee;
    [ObservableProperty] private decimal _total;
    [ObservableProperty] private decimal _paid;
    [ObservableProperty] private decimal _remaining;

    public bool CanManage => _session.IsManager;
    public bool CanReceive => _session.IsCashier;
    public bool HasOrder => SelectedOrder is not null || (IsOffline && CurrentItems.Count > 0);

    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            try
            {
                _catalog = await _sync.RefreshCatalogAsync() ?? await _api.GetAsync<CatalogResponse>("/api/catalog");
                IsOffline = false;
            }
            catch (OfflineException)
            {
                _catalog = _cache.Get<CatalogResponse>(CacheKeys.Catalog);
                IsOffline = true;
            }
            if (_catalog is null)
                throw new InvalidOperationException("Cardápio indisponível: conecte-se ao servidor ao menos uma vez.");

            Categories.Clear();
            Categories.Add(new CategoryDto(Guid.Empty, "★ Destaques", -1, null, true));
            foreach (var c in _catalog.Categories) Categories.Add(c);
            SelectedCategory = Categories.Count > 1 && !_catalog.Products.Any(p => p.Featured) ? Categories[1] : Categories[0];
        });
        await RefreshOpenOrdersAsync(silent: true);
        _refreshTimer.Start();
    }

    public override void OnLeave() => _refreshTimer.Stop();

    partial void OnSelectedCategoryChanged(CategoryDto? value) => FilterProducts();
    partial void OnSearchTextChanged(string? value) => FilterProducts();
    partial void OnSelectedOrderChanged(OrderDto? value) => ShowOrder();
    partial void OnIsOfflineChanged(bool value) => OnPropertyChanged(nameof(HasOrder));

    private void FilterProducts()
    {
        VisibleProducts.Clear();
        if (_catalog is null) return;
        IEnumerable<ProductDto> list = _catalog.Products;
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var s = SearchText.Trim();
            list = list.Where(p => p.Name.Contains(s, StringComparison.CurrentCultureIgnoreCase) || p.Code == s || p.Barcode == s);
        }
        else if (SelectedCategory is { } c)
        {
            list = c.Id == Guid.Empty ? list.Where(p => p.Featured) : list.Where(p => p.CategoryId == c.Id);
        }
        foreach (var p in list) VisibleProducts.Add(p);
    }

    /// <summary>Leitor de código de barras: Enter no campo de busca adiciona o produto exato.</summary>
    [RelayCommand]
    private async Task SearchEnterAsync()
    {
        if (VisibleProducts.Count == 1) await AddProductAsync(VisibleProducts[0]);
        else if (_catalog?.Products.FirstOrDefault(p => p.Barcode == SearchText?.Trim() || p.Code == SearchText?.Trim()) is { } exact)
            await AddProductAsync(exact);
        else return;
        SearchText = string.Empty;
    }

    private async Task RefreshOpenOrdersAsync(bool silent)
    {
        if (IsOffline) return;
        try
        {
            var orders = await _api.GetAsync<List<OrderDto>>("/api/orders?open=true");
            var selectedId = SelectedOrder?.Id;
            OpenOrders.Clear();
            foreach (var o in orders.OrderBy(o => o.Number)) OpenOrders.Add(o);
            if (selectedId is { } id)
                SelectedOrder = OpenOrders.FirstOrDefault(o => o.Id == id);
        }
        catch (OfflineException)
        {
            IsOffline = true;
        }
        catch (ApiException ex) when (!silent)
        {
            Dialogs.Error(ex.Message);
        }
        catch (ApiException)
        {
            // atualização automática: ignora erros pontuais
        }
    }

    private void ShowOrder()
    {
        CurrentItems.Clear();
        if (SelectedOrder is { } o)
        {
            foreach (var i in o.Items) CurrentItems.Add(i);
            OrderHeader = $"Pedido #{o.Number} · {Converters.Labels.Of(o.Type)}{(string.IsNullOrWhiteSpace(o.Identifier) ? "" : " · " + o.Identifier)}"
                          + (string.IsNullOrWhiteSpace(o.CustomerName) ? "" : $" · {o.CustomerName}");
            Subtotal = o.Subtotal;
            Discount = o.Discount;
            ServiceFee = o.ServiceFee;
            DeliveryFee = o.DeliveryFee;
            Total = o.Total;
            Paid = o.PaidAmount;
            Remaining = o.RemainingAmount;
        }
        else
        {
            OrderHeader = IsOffline ? "Venda offline (balcão)" : "Venda rápida (balcão)";
            Subtotal = Discount = ServiceFee = DeliveryFee = Total = Paid = Remaining = 0;
        }
        OnPropertyChanged(nameof(HasOrder));
    }

    private void RecalculateDraft()
    {
        Subtotal = CurrentItems.Sum(i => i.Total);
        Total = Math.Max(Subtotal - Discount, 0);
        Paid = DraftPayments.Sum(p => p.Amount);
        Remaining = Math.Max(Total - Paid, 0);
        OnPropertyChanged(nameof(HasOrder));
    }

    private void Replace(OrderDto order)
    {
        var index = OpenOrders.ToList().FindIndex(o => o.Id == order.Id);
        var closed = order.Status is OrderStatus.Finalizado or OrderStatus.Cancelado;
        if (closed)
        {
            if (index >= 0) OpenOrders.RemoveAt(index);
            SelectedOrder = null;
            return;
        }
        if (index >= 0) OpenOrders[index] = order;
        else OpenOrders.Add(order);
        SelectedOrder = order;
    }

    [RelayCommand]
    private void QuickSale() => SelectedOrder = null;

    [RelayCommand]
    private async Task NewOrderAsync(OrderType type)
    {
        if (IsOffline)
        {
            Dialogs.Error("Sem conexão: só é possível fazer venda rápida de balcão.");
            return;
        }
        var vm = new NewOrderViewModel(_api, type, _session.Store?.DefaultDeliveryFee ?? 0);
        var request = Dialogs.ShowDialog(() => new NewOrderDialog(vm), w => ((NewOrderDialog)w).Result);
        if (request is null) return;
        await RunAsync(async () => Replace(await _api.PostAsync<OrderDto>("/api/orders", request)));
    }

    [RelayCommand]
    private async Task AddProductAsync(ProductDto product)
    {
        if (_catalog is null) return;
        var vm = new AddItemViewModel(product, _catalog.AddonGroups);
        var needsDialog = product.Sizes.Count > 0 || product.AddonGroupIds.Count > 0 || product.SoldByWeight;
        if (needsDialog && Dialogs.ShowDialog(() => new AddItemDialog(vm), _ => (bool?)true) != true)
            return;
        if (!vm.Validate())
        {
            Dialogs.Error(vm.Error!);
            return;
        }

        if (IsOffline)
        {
            if (SelectedOrder is not null) SelectedOrder = null;
            CurrentItems.Add(vm.ToLocalItem(Guid.CreateVersion7()));
            RecalculateDraft();
            return;
        }

        var input = vm.ToInput();
        await RunAsync(async () =>
        {
            OrderDto order;
            if (SelectedOrder is null)
            {
                order = await _api.PostAsync<OrderDto>("/api/orders",
                    new OrderCreateRequest(OrderType.Balcao, null, null, null, null, null, null, null, [input], Guid.CreateVersion7()));
            }
            else
            {
                order = await _api.PostAsync<OrderDto>($"/api/orders/{SelectedOrder.Id}/items", new[] { input });
            }
            Replace(order);
            await AutoPrintKitchenAsync(order, order.Items.Where(i => i.Id == input.Id));
        });
    }

    private async Task AutoPrintKitchenAsync(OrderDto order, IEnumerable<OrderItemDto> items)
    {
        if (!_settings.Current.AutoPrintKitchen || !_printer.HasReceiptPrinter) return;
        // Venda rápida de balcão sem preparo não precisa de via; a cozinha recebe só o que tem setor.
        try
        {
            await _printer.PrintKitchenAsync(order, items.ToList());
        }
        catch (Exception ex)
        {
            ShowStatus($"Não imprimiu na cozinha: {ex.Message}", error: true);
        }
    }

    [RelayCommand]
    private async Task RemoveItemAsync()
    {
        if (SelectedItem is not { } item) return;
        if (IsOffline && SelectedOrder is null)
        {
            CurrentItems.Remove(item);
            RecalculateDraft();
            return;
        }
        if (SelectedOrder is null || item.Status == OrderItemStatus.Cancelado) return;
        if (!Dialogs.Confirm($"Cancelar o item \"{item.ProductName}\"?")) return;
        await RunAsync(async () => Replace(await _api.DeleteAsync<OrderDto>($"/api/orders/{SelectedOrder.Id}/items/{item.Id}")));
    }

    [RelayCommand]
    private async Task SetDiscountAsync()
    {
        if (!HasOrder) return;
        var text = Dialogs.Prompt("Desconto em reais (ex.: 5) ou porcentagem (ex.: 10%)", "Desconto", Discount > 0 ? Discount.ToString("N2") : "");
        if (text is null) return;
        text = text.Trim();
        decimal value;
        if (text.EndsWith('%') && decimal.TryParse(text.TrimEnd('%'), NumberStyles.Number, CultureInfo.CurrentCulture, out var pct))
            value = Math.Round(Subtotal * pct / 100m, 2);
        else if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value))
        {
            Dialogs.Error("Valor inválido.");
            return;
        }

        if (IsOffline && SelectedOrder is null)
        {
            Discount = Math.Min(Math.Max(value, 0), Subtotal);
            RecalculateDraft();
            return;
        }
        await UpdateHeaderAsync(value, ServiceFee);
    }

    [RelayCommand]
    private async Task ToggleServiceFeeAsync()
    {
        if (SelectedOrder is null) return;
        var percent = _session.Store?.ServiceFeePercent ?? 10;
        var fee = ServiceFee > 0 ? 0 : Math.Round((Subtotal - Discount) * percent / 100m, 2);
        await UpdateHeaderAsync(Discount, fee);
    }

    private Task UpdateHeaderAsync(decimal discount, decimal serviceFee)
    {
        var o = SelectedOrder!;
        return RunAsync(async () => Replace(await _api.PutAsync<OrderDto>($"/api/orders/{o.Id}",
            new OrderUpdateRequest(o.Identifier, o.CustomerId, o.CustomerName, o.CustomerPhone, o.DeliveryAddress, o.Notes,
                discount, serviceFee, o.DeliveryFee))));
    }

    [RelayCommand]
    private async Task SendToKitchenAsync()
    {
        if (SelectedOrder is not { } o) return;
        await RunAsync(async () =>
        {
            var pending = o.Items.Where(i => i.Status is OrderItemStatus.Pendente or OrderItemStatus.EmPreparo).ToList();
            if (pending.Count == 0) throw new InvalidOperationException("Não há itens pendentes para a cozinha.");
            await _printer.PrintKitchenAsync(o, pending);
        }, "Via da cozinha impressa.");
    }

    [RelayCommand]
    private Task SetStatusAsync(OrderStatus status)
    {
        if (SelectedOrder is not { } o) return Task.CompletedTask;
        return RunAsync(async () => Replace(await _api.PatchAsync<OrderDto>($"/api/orders/{o.Id}/status", new OrderStatusRequest(status))));
    }

    [RelayCommand]
    private Task PrintBillAsync()
    {
        if (SelectedOrder is not { } o) return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var pix = await PixPayloadAsync(o.RemainingAmount, $"PED{o.Number}");
            await _printer.PrintReceiptAsync(o, pix);
        }, "Conta impressa.");
    }

    private async Task<string?> PixPayloadAsync(decimal amount, string txId)
    {
        var store = _session.Store ?? _cache.Get<StoreSettingsDto>(CacheKeys.StoreSettings);
        if (string.IsNullOrWhiteSpace(store?.PixKey) || amount <= 0) return null;
        try
        {
            return PixPayload.Build(store.PixKey, store.PixMerchantName ?? store.StoreName, store.PixMerchantCity ?? store.City ?? "BRASIL", amount, txId);
        }
        catch (ArgumentException)
        {
            return await Task.FromResult<string?>(null);
        }
    }

    [RelayCommand]
    private async Task PayAsync()
    {
        if (!HasOrder || Remaining <= 0)
        {
            if (SelectedOrder is { RemainingAmount: 0 } paid && paid.Items.Count > 0) await CloseOrderAsync();
            return;
        }

        var txId = SelectedOrder is { } so ? $"PED{so.Number}" : "BALCAO";
        var vm = new PaymentViewModel(Remaining, SelectedOrder?.CustomerId is not null, a => PixPayloadAsync(a, txId));
        var ok = Dialogs.ShowDialog(() => new PaymentDialog(vm), _ => (bool?)true);
        if (ok != true) return;

        if (IsOffline && SelectedOrder is null)
        {
            var amount = Math.Min(vm.Amount, Remaining);
            DraftPayments.Add(new LocalPayment(vm.SelectedMethod.Value, amount, vm.Amount, vm.Change));
            RecalculateDraft();
            if (Remaining <= 0) await FinishOfflineSaleAsync();
            return;
        }

        await RunAsync(async () =>
        {
            var order = await _api.PostAsync<OrderDto>($"/api/orders/{SelectedOrder!.Id}/payments", new PaymentRequest(vm.SelectedMethod.Value, vm.Amount));
            Replace(order);
            if (vm.SelectedMethod.Value == PaymentMethod.Dinheiro && _settings.Current.OpenDrawerOnCash && _printer.HasReceiptPrinter)
                await TryAsync(_printer.OpenDrawerAsync);
            if (order.RemainingAmount <= 0) await CloseCoreAsync(order);
        });
    }

    [RelayCommand]
    private Task CloseOrderAsync()
    {
        if (SelectedOrder is not { } o) return Task.CompletedTask;
        return RunAsync(() => CloseCoreAsync(o));
    }

    private async Task CloseCoreAsync(OrderDto order)
    {
        var closed = await _api.PostAsync<OrderDto>($"/api/orders/{order.Id}/close");
        Replace(closed);
        if (closed.Change() > 0) ShowStatus($"Pedido #{closed.Number} finalizado. Troco: {closed.ChangeAmount:C}");
        else ShowStatus($"Pedido #{closed.Number} finalizado.");
        if (_settings.Current.AutoPrintReceipt && _printer.HasReceiptPrinter)
            await TryAsync(() => _printer.PrintReceiptAsync(closed));
    }

    private async Task FinishOfflineSaleAsync()
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.Now;
        var sale = new OfflineSaleRequest(id, now, OrderType.Balcao, null, null, null, "Venda offline", Discount, 0,
            CurrentItems.Select(i => new OrderItemInput(i.ProductId, i.Quantity, i.ProductSizeId, i.Notes,
                i.Addons.GroupBy(a => a.AddonId).Select(g => new OrderItemAddonInput(g.Key, g.Sum(x => x.Quantity))).ToList(), i.Id)).ToList(),
            DraftPayments.Select(p => new PaymentRequest(p.Method, p.Tendered)).ToList());
        _sync.EnqueueOfflineSale(sale);

        var change = DraftPayments.Sum(p => p.Change);
        var receipt = new OrderDto(id, 0, DateOnly.FromDateTime(now.DateTime), OrderType.Balcao, OrderStatus.Finalizado, "OFFLINE",
            null, null, null, null, null, Subtotal, Discount, 0, 0, Total, Paid, 0, change, now, now, null, true,
            CurrentItems.ToList(),
            DraftPayments.Select(p => new PaymentDto(Guid.NewGuid(), p.Method, p.Amount, p.Tendered, p.Change, now)).ToList());

        if (_printer.HasReceiptPrinter)
        {
            if (_settings.Current.AutoPrintKitchen) await TryAsync(() => _printer.PrintKitchenAsync(receipt));
            if (_settings.Current.AutoPrintReceipt) await TryAsync(() => _printer.PrintReceiptAsync(receipt));
            if (DraftPayments.Any(p => p.Method == PaymentMethod.Dinheiro) && _settings.Current.OpenDrawerOnCash)
                await TryAsync(_printer.OpenDrawerAsync);
        }

        CurrentItems.Clear();
        DraftPayments.Clear();
        Discount = 0;
        RecalculateDraft();
        StatusMessage = change > 0
            ? $"Venda offline salva. Troco: {change:C}. Será enviada quando a internet voltar."
            : "Venda offline salva. Será enviada quando a internet voltar.";
    }

    [RelayCommand]
    private async Task CancelOrderAsync()
    {
        if (SelectedOrder is not { } o) return;
        var reason = Dialogs.Prompt($"Motivo do cancelamento do pedido #{o.Number}:", "Cancelar pedido");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await RunAsync(async () => Replace(await _api.PostAsync<OrderDto>($"/api/orders/{o.Id}/cancel", new CancelRequest(reason))));
    }

    [RelayCommand]
    private async Task ReconnectAsync()
    {
        IsOffline = false;
        await LoadAsync();
    }

    private async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            ShowStatus($"Falha na impressora: {ex.Message}", error: true);
        }
    }
}

internal static class OrderDtoExtensions
{
    public static decimal Change(this OrderDto o) => o.ChangeAmount;
}
