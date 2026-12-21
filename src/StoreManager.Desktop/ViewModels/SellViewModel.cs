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
    /// <summary>Tem montagem (tamanho, complementos...): abre a tela de montar.</summary>
    public bool HasOptions => Product.HasOptions;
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
    /// <summary>Escolhas da montagem. Ex.: "500 ml · Granola, Banana · Nutella".</summary>
    public string? Options { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private int _quantity = 1;

    /// <summary>Observação do item (ex.: sem cebola).</summary>
    [ObservableProperty] private string? _notes;

    public decimal Total => UnitPrice * Quantity;

    public bool IsSame(int? productId, decimal unitPrice, string? options, string? notes) =>
        ProductId == productId && UnitPrice == unitPrice && (Options ?? "") == (options ?? "") && (Notes ?? "") == (notes ?? "");
}

public sealed partial class SellViewModel : ObservableObject, IPage
{
    private readonly StoreService _store;
    private readonly Session _session;
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private List<ProductCard> _all = [];
    private List<Customer> _customers = [];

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
    /// <summary>Clientes cadastrados parecidos com o que foi digitado.</summary>
    public ObservableCollection<Customer> Suggestions { get; } = [];

    [ObservableProperty] private CategoryFilter? _category;
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private OrderType _type = OrderType.Balcao;
    [ObservableProperty] private string? _customerName;
    [ObservableProperty] private decimal _discount;
    [ObservableProperty] private decimal _subtotal;
    [ObservableProperty] private decimal _total;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ItemWord))]
    private int _itemCount;
    [ObservableProperty] private int? _editingId;
    [ObservableProperty] private int? _editingNumber;
    /// <summary>Número da comanda do pedido na tela (se veio de uma comanda).</summary>
    [ObservableProperty] private int? _editingTab;
    [ObservableProperty] private string? _toast;
    [ObservableProperty] private bool _hasProducts;
    /// <summary>Cliente cadastrado ligado a este pedido (a venda entra no histórico dele).</summary>
    [ObservableProperty] private Customer? _linkedCustomer;

    public string ItemWord => ItemCount == 1 ? " item" : " itens";
    public string OrderTitle => EditingTab is { } t ? $"Comanda {t}" : EditingNumber is { } n ? $"Pedido #{n:000}" : "Novo pedido";
    public string TabButtonText => EditingTab is { } t ? $"Comanda {t}" : "Na comanda";
    public string OrderSubtitle => Labels.Of(Type) + (string.IsNullOrWhiteSpace(CustomerName) ? string.Empty : $" · {CustomerName}");

    /// <summary>O que escrever no campo de cliente, conforme o tipo.</summary>
    public string CustomerHint => Type switch
    {
        OrderType.Mesa => "Qual mesa?",
        OrderType.Delivery => "Nome e endereço de entrega",
        OrderType.Retirada => "Nome de quem vem buscar",
        _ => "Nome do cliente, se quiser"
    };

    partial void OnTypeChanged(OrderType value)
    {
        OnPropertyChanged(nameof(CustomerHint));
        OnPropertyChanged(nameof(OrderSubtitle));
    }

    partial void OnCustomerNameChanged(string? value)
    {
        OnPropertyChanged(nameof(OrderSubtitle));
        Suggestions.Clear();
        var term = value?.Trim() ?? string.Empty;
        if (LinkedCustomer is not null || term.Length < 2) return;
        foreach (var c in _customers.Where(c => c.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                                                || (c.Phone ?? string.Empty).Contains(term)).Take(3))
            Suggestions.Add(c);
    }
    partial void OnEditingNumberChanged(int? value) => OnPropertyChanged(nameof(OrderTitle));
    partial void OnEditingTabChanged(int? value)
    {
        OnPropertyChanged(nameof(OrderTitle));
        OnPropertyChanged(nameof(TabButtonText));
    }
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
        _customers = _store.GetCustomers().Select(c => c.Customer).ToList();
        if (LinkedCustomer is { } linked) LinkedCustomer = _customers.FirstOrDefault(c => c.Id == linked.Id);
    }

    [RelayCommand]
    public void LinkCustomer(Customer customer)
    {
        LinkedCustomer = customer;
        CustomerName = Type == OrderType.Delivery && !string.IsNullOrWhiteSpace(customer.Address)
            ? $"{customer.Name} · {customer.Address}"
            : customer.Name;
    }

    [RelayCommand]
    private void UnlinkCustomer()
    {
        LinkedCustomer = null;
        CustomerName = null;
    }

    /// <summary>Cadastra o cliente com o nome que já foi digitado e liga ao pedido.</summary>
    [RelayCommand]
    private void RegisterCustomer()
    {
        var dialog = new CustomerDialog(_store, null, CustomerName);
        if (dialog.ShowDialog() != true || dialog.Saved is null) return;
        _customers.Add(dialog.Saved);
        LinkCustomer(dialog.Saved);
    }

    private void Filter()
    {
        var term = Search.Trim();
        var found = _all.Where(p =>
            (Category?.Id is null || p.Product.CategoryId == Category.Id) &&
            (term.Length == 0 || p.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))).ToList();
        if (Visible.SequenceEqual(found)) return; // nada mudou: não refaz os cartões nem a animação
        Visible.Clear();
        foreach (var p in found) Visible.Add(p);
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
        if (card.HasOptions)
        {
            var dialog = new BuildItemDialog(card.Product, card.Photo);
            if (dialog.ShowDialog() != true) return;
            AddLine(card, dialog.UnitPrice, dialog.Quantity, dialog.Options, dialog.Notes);
        }
        else AddLine(card, card.Price, 1, null, null);
    }

    /// <summary>Soma na linha igual (mesmo produto, escolhas e observação) ou cria outra.</summary>
    private void AddLine(ProductCard card, decimal unitPrice, int quantity, string? options, string? notes)
    {
        var line = Lines.FirstOrDefault(l => l.IsSame(card.Product.Id, unitPrice, options, notes));
        if (line is not null)
        {
            line.Quantity += quantity;
            return;
        }
        line = new CartLine { ProductId = card.Product.Id, Name = card.Name, UnitPrice = unitPrice, Photo = card.Photo, Options = options, Quantity = quantity, Notes = notes };
        line.PropertyChanged += (_, _) => Recalculate();
        Lines.Add(line);
    }

    /// <summary>Escrever ou mudar a observação do item (ex.: sem cebola, bem passado).</summary>
    [RelayCommand]
    private void EditNote(CartLine line)
    {
        var text = Dialogs.Prompt("Observação", $"O que a cozinha precisa saber sobre {line.Name}?", line.Notes, "Sem cebola, bem passado...");
        if (text is null) return;
        line.Notes = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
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
        var text = Dialogs.Prompt("Dar desconto", "Quanto você quer tirar do total?", Discount == 0 ? null : Discount.ToString("0.00"), "2,00");
        if (text is null) return;
        if (!decimal.TryParse(text.Replace("R$", "").Trim(), out var value) || value < 0)
        {
            Dialogs.Error("Não entendi o desconto. Use só números, tipo 2,50.");
            return;
        }
        Discount = Math.Min(value, Subtotal);
    }

    [RelayCommand]
    private void Clear()
    {
        if (Lines.Count > 0 && EditingId is null &&
            !Dialogs.Confirm("Limpar o pedido?", "Os itens vão sair da tela e não dá para desfazer.", "Limpar", danger: true))
            return;
        Reset();
    }

    private void Reset()
    {
        Lines.Clear();
        Discount = 0;
        LinkedCustomer = null;
        CustomerName = null;
        Type = OrderType.Balcao;
        EditingId = null;
        EditingNumber = null;
        EditingTab = null;
    }

    private List<SaleLine> Items() => Lines.Select(l => new SaleLine(l.ProductId, l.Name, l.UnitPrice, l.Quantity, l.Options, l.Notes)).ToList();

    [RelayCommand]
    private void Pay()
    {
        if (Lines.Count == 0)
        {
            Dialogs.Error("Ainda não tem nada no pedido. Toque num produto para começar.");
            return;
        }
        if (!EnsureCashOpen()) return;
        var title = EditingTab is { } tab ? $"Comanda {tab}" : EditingNumber is { } n ? $"Pedido #{n:000}" : "Pedido";
        var dialog = new PaymentDialog(Total, $"{_store.StoreName} - {title}", _main.Payments);
        if (dialog.ShowDialog() != true) return;
        Try(() =>
        {
            var fromTab = EditingTab is not null; // a comanda já foi para a cozinha quando os itens foram lançados
            // O que foi somado à comanda agora, antes de pagar, ainda não foi para a cozinha.
            var tabNew = fromTab && EditingId is { } tabId
                ? Kitchen.NewItems(_store.GetOpenSales().FirstOrDefault(x => x.Id == tabId)?.Items ?? [], Items()) : null;
            var sale = _store.SaveSale(EditingId, Type, CustomerName, Items(), Discount, _session.User?.Name, dialog.Method, dialog.Received,
                LinkedCustomer?.Id, dialog.Provider, dialog.Reference);
            ShowToast(sale.Change > 0
                ? $"Venda #{sale.Number:000} feita. Troco de {sale.Change:C}"
                : $"Venda #{sale.Number:000} feita, no {Labels.Of(sale.PaymentMethod).ToLower()}");
            Reset();
            if (fromTab)
            {
                _store.CompleteSale(sale.Id); // comanda paga: o cliente já foi servido, não entra na fila da cozinha
                if (tabNew is { Count: > 0 }) _main.AutoPrint(sale, tabNew);
            }
            else if (sale.KitchenPrints == 0) _main.AutoPrint(sale); // já impresso antes (ex.: pedido do WhatsApp): não repete
        });
    }

    /// <summary>Para receber, o caixa precisa estar aberto. Oferece abrir na hora.</summary>
    private bool EnsureCashOpen()
    {
        if (_store.GetOpenCash() is not null) return true;
        var text = Dialogs.Prompt("Abrir o caixa", "Antes de receber, abra o caixa. Quanto tem de troco na gaveta?", "0,00", "100,00");
        if (text is null) return false;
        if (!decimal.TryParse(text.Replace("R$", "").Trim(), out var amount) || amount < 0)
        {
            Dialogs.Error("Não entendi o valor do troco. Use só números, tipo 100 ou 50,00.");
            return false;
        }
        try
        {
            _store.OpenCash(amount, _session.User?.Name);
            _main.RefreshCash();
            return true;
        }
        catch (StoreException ex)
        {
            Dialogs.Error(ex.Message);
            return false;
        }
    }

    [RelayCommand]
    private void SaveForLater()
    {
        if (Lines.Count == 0)
        {
            Dialogs.Error("Ainda não tem nada no pedido. Toque num produto para começar.");
            return;
        }
        Try(() =>
        {
            var sale = _store.SaveSale(EditingId, Type, CustomerName, Items(), Discount, _session.User?.Name, customerId: LinkedCustomer?.Id);
            ShowToast($"Pedido #{sale.Number:000} guardado. Ele está em Pedidos.");
            Reset();
        });
    }

    /// <summary>
    /// Lança os itens na comanda. Pedido novo: pergunta o número e soma ao que já está na comanda.
    /// Pedido que veio de uma comanda: salva as mudanças nela.
    /// </summary>
    [RelayCommand]
    private void SendToTab()
    {
        if (Lines.Count == 0)
        {
            Dialogs.Error("Ainda não tem nada no pedido. Toque num produto para começar.");
            return;
        }
        if (EditingTab is { } current)
        {
            Try(() =>
            {
                var before = _store.FindOpenTab(current)?.Items ?? [];
                var added = Kitchen.NewItems(before, Items());
                var saved = _store.SaveSale(EditingId, Type, CustomerName, Items(), Discount, _session.User?.Name, customerId: LinkedCustomer?.Id);
                ShowToast($"Comanda {current} atualizada. Já soma {saved.Total:C}");
                Reset();
                if (added.Count > 0) _main.AutoPrint(saved, added);
            });
            return;
        }
        var text = Dialogs.Prompt("Lançar na comanda", "Qual é o número dela?", null, "12");
        if (text is null) return;
        if (!int.TryParse(text.Trim(), out var number) || number <= 0)
        {
            Dialogs.Error("A comanda precisa ser um número, tipo 12.");
            return;
        }
        Try(() =>
        {
            var opening = EditingId is not null || _store.FindOpenTab(number) is null;
            var added = Items().Select(l => new SaleItem { ProductName = l.Name, Quantity = l.Quantity, Options = l.Options, Notes = l.Notes }).ToList();
            var sale = EditingId is not null
                ? _store.SaveSale(EditingId, Type, CustomerName, Items(), Discount, _session.User?.Name, customerId: LinkedCustomer?.Id, tabNumber: number)
                : _store.AddToTab(number, Items(), Type, CustomerName, _session.User?.Name, LinkedCustomer?.Id, Discount);
            ShowToast(opening
                ? $"Comanda {number} aberta com {sale.Total:C}"
                : $"Foi para a comanda {number}. Já soma {sale.Total:C}");
            Reset();
            _main.AutoPrint(sale, opening ? null : added); // comanda nova: papel normal; depois, só "MAIS ITENS"
        });
    }

    /// <summary>Traz um pedido em aberto de volta para a tela.</summary>
    public void LoadSale(Sale sale)
    {
        Reset();
        EditingId = sale.Id;
        EditingNumber = sale.Number;
        EditingTab = sale.TabNumber;
        Type = sale.Type;
        LinkedCustomer = _customers.FirstOrDefault(c => c.Id == sale.CustomerId);
        CustomerName = sale.CustomerName;
        foreach (var i in sale.Items)
        {
            var photo = _all.FirstOrDefault(p => p.Product.Id == i.ProductId)?.Photo;
            var line = new CartLine
            {
                ProductId = i.ProductId, Name = i.ProductName, UnitPrice = i.UnitPrice, Photo = photo, Quantity = i.Quantity,
                Options = i.Options, Notes = i.Notes
            };
            line.PropertyChanged += (_, _) => Recalculate();
            Lines.Add(line);
        }
        Discount = sale.Discount;
    }

    /// <summary>Começa uma venda já ligada ao cliente (botão da tela Clientes).</summary>
    public void StartFor(Customer customer)
    {
        if (Lines.Count == 0 && EditingId is null) Reset();
        if (_customers.All(c => c.Id != customer.Id)) _customers.Add(customer);
        LinkCustomer(customer);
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
