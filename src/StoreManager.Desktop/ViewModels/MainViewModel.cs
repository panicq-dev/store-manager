using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Telas do app.</summary>
public enum Page { Vender, Pedidos, Caixa, Clientes, Produtos, Resumo, Ajustes }

/// <summary>Toda tela sabe se recarregar quando é aberta.</summary>
public interface IPage
{
    void Load();
}

/// <summary>Janela principal: menu lateral e tela atual.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly StoreService _store;

    public MainViewModel(StoreService store, Session session, ThemeService theme)
    {
        _store = store;
        Session = session;
        Theme = theme;
        Payments = new PaymentGateway(store);
        Printer = new KitchenPrinter(store);
        WhatsApp = new WhatsAppService(store);
        WhatsApp.Pending.CollectionChanged += (_, _) => OnPropertyChanged(nameof(WhatsAppNotice));
        WhatsApp.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(WhatsAppService.WaitingChats) or nameof(WhatsAppService.Problem)) OnPropertyChanged(nameof(WhatsAppNotice)); };
        WhatsApp.Start();
        Sell = new SellViewModel(store, session, this);
        Customers = new CustomersViewModel(store, session, this);
        Cash = new CashViewModel(store, session, this);
        Orders = new OrdersViewModel(store, session, this);
        Products = new ProductsViewModel(store);
        Summary = new SummaryViewModel(store);
        Settings = new SettingsViewModel(store, session, theme, this);
        StoreName = store.StoreName;
        Go(Page.Vender);
    }

    public Session Session { get; }
    public ThemeService Theme { get; }
    public PaymentGateway Payments { get; }
    public WhatsAppService WhatsApp { get; }
    public KitchenPrinter Printer { get; }

    /// <summary>Se "imprimir sozinho" estiver ligado, manda o papel para a cozinha. A venda nunca falha por causa disso.</summary>
    public void AutoPrint(Core.Data.Sale sale, IReadOnlyList<Core.Data.SaleItem>? onlyNew = null)
    {
        if (!Printer.AutoPrint) return;
        try { Printer.Print(sale, onlyNew, open: false); }
        catch (StoreException ex)
        {
            Dialogs.Error($"A venda está salva, mas o papel da cozinha não saiu. {ex.Message}\n\nVocê pode imprimir de novo em Pedidos.");
        }
    }

    /// <summary>Faixa verde no topo quando há pedido do WhatsApp esperando resposta ou o robô parou de atender.</summary>
    public string? WhatsAppNotice => WhatsApp.Pending.Count switch
    {
        0 => WhatsApp.WaitingChats switch
        {
            0 => WhatsApp.Problem,
            1 => "Um cliente espera sua resposta no WhatsApp",
            var c => $"{c} clientes esperam sua resposta no WhatsApp"
        },
        1 => $"Pedido novo pelo WhatsApp: #{WhatsApp.Pending[0].Numero} de {WhatsApp.Pending[0].CustomerLabel} ({WhatsApp.Pending[0].Total:C})",
        var n => $"{n} pedidos novos pelo WhatsApp esperando resposta"
    };

    [RelayCommand]
    private void OpenWhatsAppOrder()
    {
        if (WhatsApp.Pending.Count == 0)
        {
            if (WhatsApp.WaitingChats > 0 || WhatsApp.Problem is null) OpenChats();
            else if (IsAdmin) new Views.Dialogs.WhatsAppSettingsDialog(WhatsApp).ShowDialog();
            else Dialogs.Info("WhatsApp", "Só o administrador liga o WhatsApp. Ele fica em Configurações, Loja, Pedidos pelo WhatsApp.");
            return;
        }
        var dialog = new Views.Dialogs.WhatsAppOrderDialog(WhatsApp, WhatsApp.Pending[0], Session.User?.Name);
        if (dialog.ShowDialog() == true && dialog.Sale is { } sale)
        {
            AutoPrint(sale);
            RefreshOpenOrders();
            if (Page == Page.Pedidos) Orders.Load();
            Dialogs.Info("Pedido aceito", dialog.Warning is { } w
                ? $"O pedido #{sale.Number:000} está em Pedidos, mas o cliente ainda não foi avisado. {w}"
                : $"O cliente já sabe. O pedido #{sale.Number:000} está em Pedidos, esperando o pagamento.");
        }
    }

    [RelayCommand]
    public void OpenChats() => new Views.Dialogs.WhatsAppChatsDialog(WhatsApp).ShowDialog();

    public SellViewModel Sell { get; }
    public CustomersViewModel Customers { get; }
    public CashViewModel Cash { get; }
    public OrdersViewModel Orders { get; }
    public ProductsViewModel Products { get; }
    public SummaryViewModel Summary { get; }
    public SettingsViewModel Settings { get; }

    public bool IsAdmin => Session.IsAdmin;
    public string UserName => Session.User?.Name ?? string.Empty;
    public string UserInitial => string.IsNullOrWhiteSpace(UserName) ? "?" : UserName.Trim()[..1].ToUpperInvariant();

    [ObservableProperty] private string _storeName = string.Empty;
    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private Page _page;
    [ObservableProperty] private int _openOrders;
    /// <summary>Aviso de mensalidade perto de vencer (vazio = sem aviso).</summary>
    [ObservableProperty] private string? _licenseNotice;
    /// <summary>Caixa aberto? (mostra um aviso no menu quando está fechado)</summary>
    [ObservableProperty] private bool _cashOpen;

    public void RefreshCash() => CashOpen = _store.GetOpenCash() is not null;

    /// <summary>Usado pelo menu (RadioButton ligado à página atual).</summary>
    partial void OnPageChanged(Page value) => Go(value);

    [RelayCommand]
    public void Go(Page page)
    {
        if (!IsAdmin && page is Page.Produtos or Page.Resumo or Page.Ajustes) page = Page.Vender;
        if (Page != page) { Page = page; return; }
        IPage target = page switch
        {
            Page.Pedidos => Orders,
            Page.Clientes => Customers,
            Page.Caixa => Cash,
            Page.Produtos => Products,
            Page.Resumo => Summary,
            Page.Ajustes => Settings,
            _ => Sell
        };
        target.Load();
        CurrentPage = target;
        RefreshOpenOrders();
        RefreshCash();
    }

    public void RefreshOpenOrders() => OpenOrders = _store.GetOpenSales().Count;

    public event Action? LogoutRequested;

    [RelayCommand]
    private void Logout()
    {
        if (Sell.Lines.Count > 0 && !Dialogs.Confirm("Sair agora?", "O pedido que está na tela de vendas não foi guardado e vai se perder.", "Sair mesmo assim", danger: true))
            return;
        WhatsApp.Stop();
        LogoutRequested?.Invoke();
    }
}
