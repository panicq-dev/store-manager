using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.Views.Dialogs;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Produto como aparece nos cartões.</summary>
public sealed record ProductCard(Product Product, string? Photo)
{
    public string Name => Product.Name;
    public string? Description => Product.Description;
    public decimal Price => Product.Price;
    public bool Popular => Product.Popular;
    public bool Active => Product.Active;
    public string CategoryName => Product.Category?.Name ?? "Sem categoria";
}

/// <summary>Filtro de categoria ("Todos" tem Id nulo).</summary>
public sealed record CategoryFilter(int? Id, string Name);

/// <summary>Linha do pedido atual.</summary>
public sealed partial class CartLine : ObservableObject
{
    public int? ProductId { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal UnitPrice { get; init; }
    public string? Photo { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private int _quantity = 1;

    public decimal Total => UnitPrice * Quantity;
}

public sealed partial class SellViewModel : ObservableObject, IPage
{
    private readonly StoreService _store;
    private readonly Session _session;
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private List<ProductCard> _all = [];

    public SellViewModel(StoreService store, Session session, MainViewModel main)
    {
        _store = store;
        _session = session;
        _main = main;
        Lines.CollectionChanged += (_, _) => Recalculate();
        _toastTimer.Tick += (_, _) => { Toast = null; _toastTimer.Stop(); };
    }

    public ObservableCollection<CategoryFilter> Categories { get; } = [];
    public ObservableCollection<ProductCard> Visible { get; } = [];
    public ObservableCollection<CartLine> Lines { get; } = [];

    [ObservableProperty] private CategoryFilter? _category;
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private OrderType _type = OrderType.Balcao;
    [ObservableProperty] private string? _customerName;
    [ObservableProperty] private decimal _discount;
    [ObservableProperty] private decimal _subtotal;
    [ObservableProperty] private decimal _total;
    [ObservableProperty] private int _itemCount;
    [ObservableProperty] private int? _editingId;
    [ObservableProperty] private int? _editingNumber;
    [ObservableProperty] private string? _toast;
    [ObservableProperty] private bool _hasProducts;

    public string OrderTitle => EditingNumber is { } n ? $"Pedido #{n:000}" : "Novo pedido";
    public string OrderSubtitle => Labels.Of(Type) + (string.IsNullOrWhiteSpace(CustomerName) ? string.Empty : $" · {CustomerName}");

    /// <summary>O que escrever no campo de cliente, conforme o tipo.</summary>
    public string CustomerHint => Type switch
    {
        OrderType.Mesa => "Número da mesa (ex.: Mesa 4)",
        OrderType.Delivery => "Nome e endereço do cliente",
        OrderType.Retirada => "Nome de quem vem buscar",
        _ => "Nome do cliente (opcional)"
    };

    partial void OnTypeChanged(OrderType value)
    {
        OnPropertyChanged(nameof(CustomerHint));
        OnPropertyChanged(nameof(OrderSubtitle));
    }

    partial void OnCustomerNameChanged(string? value) => OnPropertyChanged(nameof(OrderSubtitle));
    partial void OnEditingNumberChanged(int? value) => OnPropertyChanged(nameof(OrderTitle));
    partial void OnCategoryChanged(CategoryFilter? value) => Filter();
    partial void OnSearchChanged(string value) => Filter();
    partial void OnDiscountChanged(decimal value) => Recalculate();

    public void Load()
    {
        _all = _store.GetProducts().Select(p => new ProductCard(p, _store.PhotoPath(p))).ToList();
        HasProducts = _all.Count > 0;
        var selected = Category?.Id;
        Categories.Clear();
        Categories.Add(new CategoryFilter(null, "Todos"));
        foreach (var c in _store.GetCategories().Where(c => _all.Any(p => p.Product.CategoryId == c.Id)))
            Categories.Add(new CategoryFilter(c.Id, c.Name));
        Category = Categories.FirstOrDefault(c => c.Id == selected) ?? Categories[0];
        Filter();
    }

    private void Filter()
    {
        var term = Search.Trim();
        Visible.Clear();
        foreach (var p in _all.Where(p =>
                     (Category?.Id is null || p.Product.CategoryId == Category.Id) &&
                     (term.Length == 0 || p.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))))
            Visible.Add(p);
    }

    private void Recalculate()
    {
        Subtotal = Lines.Sum(l => l.Total);
        if (Discount > Subtotal) Discount = Subtotal;
        Total = Math.Max(0, Subtotal - Discount);
        ItemCount = Lines.Sum(l => l.Quantity);
    }

    [RelayCommand]
    private void Add(ProductCard card)
    {
        var line = Lines.FirstOrDefault(l => l.ProductId == card.Product.Id);
        if (line is null)
        {
            line = new CartLine { ProductId = card.Product.Id, Name = card.Name, UnitPrice = card.Price, Photo = card.Photo };
            line.PropertyChanged += (_, _) => Recalculate();
            Lines.Add(line);
        }
        else line.Quantity++;
    }

    [RelayCommand]
    private void AddFirstMatch()
    {
        if (Visible.Count > 0) Add(Visible[0]);
    }

    [RelayCommand]
    private void Increment(CartLine line) => line.Quantity++;

    [RelayCommand]
    private void Decrement(CartLine line)
    {
        if (line.Quantity > 1) line.Quantity--;
        else Lines.Remove(line);
    }

    [RelayCommand]
    private void SetDiscount()
    {
        if (Lines.Count == 0) return;
        var text = Dialogs.Prompt("Dar desconto", "Quanto de desconto, em reais?", Discount == 0 ? null : Discount.ToString("0.00"), "Ex.: 2,00");
        if (text is null) return;
        if (!decimal.TryParse(text.Replace("R$", "").Trim(), out var value) || value < 0)
        {
            Dialogs.Error("Digite só o valor, por exemplo 2,50.");
            return;
        }
        Discount = Math.Min(value, Subtotal);
    }

    [RelayCommand]
    private void Clear()
    {
        if (Lines.Count > 0 && EditingId is null &&
            !Dialogs.Confirm("Limpar o pedido?", "Todos os itens vão sair da tela.", "Limpar", danger: true))
            return;
        Reset();
    }

    private void Reset()
    {
        Lines.Clear();
        Discount = 0;
        CustomerName = null;
        Type = OrderType.Balcao;
        EditingId = null;
        EditingNumber = null;
    }

    private IEnumerable<(int?, string, decimal, int)> Items() => Lines.Select(l => (l.ProductId, l.Name, l.UnitPrice, l.Quantity));

    [RelayCommand]
    private void Pay()
    {
        if (Lines.Count == 0)
        {
            Dialogs.Error("O pedido está vazio. Toque nos produtos para adicionar.");
            return;
        }
        var dialog = new PaymentDialog(Total);
        if (dialog.ShowDialog() != true) return;
        Try(() =>
        {
            var sale = _store.SaveSale(EditingId, Type, CustomerName, Items(), Discount, _session.User?.Name, dialog.Method, dialog.Received);
            ShowToast(sale.Change > 0
                ? $"Venda #{sale.Number:000} registrada! Troco: {sale.Change:C}"
                : $"Venda #{sale.Number:000} registrada! ({Labels.Of(sale.PaymentMethod)})");
            Reset();
        });
    }

    [RelayCommand]
    private void SaveForLater()
    {
        if (Lines.Count == 0)
        {
            Dialogs.Error("O pedido está vazio. Toque nos produtos para adicionar.");
            return;
        }
        Try(() =>
        {
            var sale = _store.SaveSale(EditingId, Type, CustomerName, Items(), Discount, _session.User?.Name);
            ShowToast($"Pedido #{sale.Number:000} guardado em \"Pedidos\". Dá para continuar depois.");
            Reset();
        });
    }

    /// <summary>Traz um pedido em aberto de volta para a tela.</summary>
    public void LoadSale(Sale sale)
    {
        Reset();
        EditingId = sale.Id;
        EditingNumber = sale.Number;
        Type = sale.Type;
        CustomerName = sale.CustomerName;
        foreach (var i in sale.Items)
        {
            var photo = _all.FirstOrDefault(p => p.Product.Id == i.ProductId)?.Photo;
            var line = new CartLine { ProductId = i.ProductId, Name = i.ProductName, UnitPrice = i.UnitPrice, Photo = photo, Quantity = i.Quantity };
            line.PropertyChanged += (_, _) => Recalculate();
            Lines.Add(line);
        }
        Discount = sale.Discount;
    }

    [RelayCommand]
    private void OpenOrders() => _main.Go(Page.Pedidos);

    private void ShowToast(string message)
    {
        Toast = message;
        _toastTimer.Stop();
        _toastTimer.Start();
        _main.RefreshOpenOrders();
    }

    private static void Try(Action action)
    {
        try { action(); }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }
}
