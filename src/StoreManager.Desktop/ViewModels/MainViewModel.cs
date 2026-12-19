using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.ViewModels;

public sealed record NavItem(string Title, SymbolRegular Icon, Type ViewModelType);

/// <summary>Janela principal: menu por perfil, tela atual e barra de status (online, sincronização, usuário).</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly SessionService _session;
    private readonly ApiClient _api;
    private readonly SyncService _sync;
    private readonly UpdateService _updates;

    public MainViewModel(IServiceProvider services, SessionService session, ApiClient api, SyncService sync, UpdateService updates)
    {
        _services = services;
        _session = session;
        _api = api;
        _sync = sync;
        _updates = updates;
        _api.ConnectivityChanged += online => Application.Current.Dispatcher.Invoke(() => UpdateStatus(online));
        _sync.StatusChanged += () => Application.Current.Dispatcher.Invoke(() => UpdateStatus(_api.IsOnline));
    }

    public ObservableCollection<NavItem> Items { get; } = [];

    [ObservableProperty] private NavItem? _selectedItem;
    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private string _userName = string.Empty;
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
        RoleName = Labels.Of(user.Role);
        StoreName = _session.Store?.StoreName ?? "Store Manager";

        Items.Clear();
        if (_session.IsCashier) Items.Add(new NavItem("Painel", SymbolRegular.DataBarVertical24, typeof(DashboardViewModel)));
        Items.Add(new NavItem("PDV e comandas", SymbolRegular.Cart24, typeof(PosViewModel)));
        Items.Add(new NavItem("Cozinha", SymbolRegular.FoodPizza24, typeof(KitchenViewModel)));
        if (_session.IsCashier) Items.Add(new NavItem("Caixa", SymbolRegular.Wallet24, typeof(CashViewModel)));
        Items.Add(new NavItem("Clientes", SymbolRegular.PersonAccounts24, typeof(CustomersViewModel)));
        if (_session.IsManager)
        {
            Items.Add(new NavItem("Cardápio", SymbolRegular.Food24, typeof(ProductsViewModel)));
            Items.Add(new NavItem("Estoque", SymbolRegular.BoxMultiple24, typeof(StockViewModel)));
            Items.Add(new NavItem("Financeiro", SymbolRegular.ReceiptMoney24, typeof(FinancialViewModel)));
            Items.Add(new NavItem("Relatórios", SymbolRegular.DocumentTable24, typeof(ReportsViewModel)));
            Items.Add(new NavItem("Usuários", SymbolRegular.PersonAdd24, typeof(UsersViewModel)));
        }
        Items.Add(new NavItem("Configurações", SymbolRegular.BuildingShop24, typeof(SettingsViewModel)));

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
        ConnectionText = online ? (_session.OfflineLogin ? "Online (entre de novo para sincronizar)" : "Online") : "Offline";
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
