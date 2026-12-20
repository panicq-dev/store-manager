using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Item do menu: nome, frase curta, explicação do que fazer na tela, ícone, cor e grupo.</summary>
public sealed record NavItem(string Title, string Description, string Help, SymbolRegular Icon, string Color, string Group, Type ViewModelType);

/// <summary>Janela principal: menu por perfil, tela atual e barra de status (online, sincronização, usuário).</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly SessionService _session;
    private readonly ApiClient _api;
    private readonly SyncService _sync;
    private readonly UpdateService _updates;

    public MainViewModel(IServiceProvider services, SessionService session, ApiClient api, SyncService sync, UpdateService updates, ThemeService theme)
    {
        Theme = theme;
        _services = services;
        _session = session;
        _api = api;
        _sync = sync;
        _updates = updates;
        _api.ConnectivityChanged += online => Application.Current.Dispatcher.Invoke(() => UpdateStatus(online));
        _sync.StatusChanged += () => Application.Current.Dispatcher.Invoke(() => UpdateStatus(_api.IsOnline));
    }

    public ObservableCollection<NavItem> Items { get; } = [];

    /// <summary>Tema claro/escuro (botão no topo da janela).</summary>
    public ThemeService Theme { get; }

    [ObservableProperty] private NavItem? _selectedItem;
    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private string _userName = string.Empty;
    [ObservableProperty] private string _userInitial = "?";
    [ObservableProperty] private string _roleName = string.Empty;
    [ObservableProperty] private string _storeName = string.Empty;
    [ObservableProperty] private bool _isOnline = true;
    [ObservableProperty] private string _connectionText = "Online";
    [ObservableProperty] private int _pendingSync;
    [ObservableProperty] private string? _syncError;
    [ObservableProperty] private string? _updateVersion;
    [ObservableProperty] private bool _needsRelogin;

    public string Version => _updates.CurrentVersion;

    public void Initialize()
    {
        var user = _session.User!;
        UserName = user.Name;
        UserInitial = string.IsNullOrWhiteSpace(user.Name) ? "?" : user.Name.Trim()[..1].ToUpperInvariant();
        RoleName = Labels.Of(user.Role);
        StoreName = _session.Store?.StoreName ?? "Store Manager";

        const string vender = "VENDER";
        const string gerenciar = "GERENCIAR";
        const string sistema = "SISTEMA";
        Items.Clear();
        if (_session.IsCashier)
            Items.Add(new NavItem("Painel", "Resumo do dia e atalhos",
                "Veja como está o dia e use os botões coloridos para ir direto ao que você precisa.",
                SymbolRegular.DataBarVertical24, "#3949AB", vender, typeof(DashboardViewModel)));
        Items.Add(new NavItem("Vender (PDV)", "Fazer vendas e comandas",
            "Passo 1: escolha o tipo de pedido à esquerda.  Passo 2: toque nos produtos.  Passo 3: clique em RECEBER.",
            SymbolRegular.Cart24, "#1E8E3E", vender, typeof(PosViewModel)));
        Items.Add(new NavItem("Cozinha", "Pedidos para preparar",
            "Cada cartão é um pedido. Clique em PRONTO quando terminar de preparar. A tela se atualiza sozinha.",
            SymbolRegular.FoodPizza24, "#E8710A", vender, typeof(KitchenViewModel)));
        if (_session.IsCashier)
            Items.Add(new NavItem("Caixa", "Abrir, fechar, sangria",
                "Abra o caixa no começo do dia e feche no fim. Tirou ou colocou dinheiro na gaveta? Registre aqui.",
                SymbolRegular.Wallet24, "#00796B", vender, typeof(CashViewModel)));
        Items.Add(new NavItem("Clientes", "Cadastro e fiado",
            "Cadastre clientes, veja quem está devendo no fiado e receba os pagamentos.",
            SymbolRegular.PersonAccounts24, "#1A73E8", vender, typeof(CustomersViewModel)));
        if (_session.IsManager)
        {
            Items.Add(new NavItem("Cardápio", "Produtos e preços",
                "Cadastre produtos, preços, tamanhos e complementos (adicionais como granola, leite em pó...).",
                SymbolRegular.Food24, "#8E24AA", gerenciar, typeof(ProductsViewModel)));
            Items.Add(new NavItem("Estoque", "Insumos, compras, perdas",
                "Controle o que tem na loja. Registre compras de fornecedores, perdas e contagens.",
                SymbolRegular.BoxMultiple24, "#6D4C41", gerenciar, typeof(StockViewModel)));
            Items.Add(new NavItem("Financeiro", "Contas a pagar e receber",
                "Anote as contas (aluguel, luz, fornecedores) e marque como paga quando pagar.",
                SymbolRegular.ReceiptMoney24, "#AD1457", gerenciar, typeof(FinancialViewModel)));
            Items.Add(new NavItem("Relatórios", "Vendas e comparação",
                "Escolha um período e veja quanto vendeu, o que mais saiu e compare com outro período.",
                SymbolRegular.DocumentTable24, "#00838F", gerenciar, typeof(ReportsViewModel)));
            Items.Add(new NavItem("Usuários", "Quem pode entrar",
                "Crie um acesso para cada funcionário e escolha o que cada um pode fazer.",
                SymbolRegular.PersonAdd24, "#546E7A", gerenciar, typeof(UsersViewModel)));
        }
        Items.Add(new NavItem("Configurações", "Loja, impressora, tema",
            "Dados da loja, chave Pix, impressoras e aparência do aplicativo.",
            SymbolRegular.Settings24, "#757575", sistema, typeof(SettingsViewModel)));

        // Atendente e cozinha começam no PDV/cozinha; os demais no painel.
        SelectedItem = _session.User!.Role == Domain.Enums.UserRole.Cozinha
            ? Items.First(i => i.ViewModelType == typeof(KitchenViewModel))
            : Items[0];

        UpdateStatus(_api.IsOnline && !_session.OfflineLogin);
        _sync.Start();
        _ = CheckUpdatesAsync();
    }

    partial void OnSelectedItemChanged(NavItem? value)
    {
        if (value is null) return;
        Navigate(value.ViewModelType);
    }

    /// <summary>Vai para uma tela pelo menu (usado pelos atalhos do painel). Ignora se o usuário não tem acesso.</summary>
    public void NavigateTo(Type viewModelType)
    {
        var item = Items.FirstOrDefault(i => i.ViewModelType == viewModelType);
        if (item is not null) SelectedItem = item;
    }

    public void Navigate(Type viewModelType)
    {
        CurrentPage?.OnLeave();
        var page = (PageViewModel)_services.GetRequiredService(viewModelType);
        CurrentPage = page;
        _ = page.LoadAsync().ContinueWith(t =>
        {
            if (t.Exception is { } ex)
                Application.Current.Dispatcher.Invoke(() =>
                    _services.GetRequiredService<IDialogService>().Error(ex.InnerException?.Message ?? ex.Message));
        });
    }

    private void UpdateStatus(bool online)
    {
        IsOnline = online;
        NeedsRelogin = online && _session.OfflineLogin;
        ConnectionText = online
            ? (_session.OfflineLogin ? "Conectado (saia e entre de novo para enviar as vendas)" : "Conectado ao servidor")
            : "Sem conexão: as vendas ficam guardadas neste computador";
        PendingSync = _sync.PendingCount;
        SyncError = _sync.LastError;
    }

    [RelayCommand]
    private Task SyncNowAsync() => _sync.SyncAsync();

    [RelayCommand]
    private void Logout()
    {
        CurrentPage?.OnLeave();
        CurrentPage = null;
        _sync.Stop();
        _api.Token = null;
        _session.End();
        var main = Application.Current.MainWindow;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        main?.Close();
        ((App)Application.Current).ShowLogin();
    }

    private async Task CheckUpdatesAsync()
    {
        try
        {
            UpdateVersion = await _updates.CheckAsync();
        }
        catch
        {
            // sem internet ou sem releases publicados: ignora
        }
    }

    [RelayCommand]
    private void ApplyUpdate() => _updates.ApplyAndRestart();
}
