using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Login, primeiro acesso (cria loja e administrador) e endereço do servidor.</summary>
public sealed partial class LoginViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly SessionService _session;
    private readonly LocalSettingsStore _settings;
    private readonly LocalCache _cache;
    private readonly SyncService _sync;

    public LoginViewModel(ApiClient api, SessionService session, LocalSettingsStore settings, LocalCache cache, SyncService sync)
    {
        _api = api;
        _session = session;
        _settings = settings;
        _cache = cache;
        _sync = sync;
        _username = settings.Current.LastUsername ?? string.Empty;
        _apiBaseUrl = settings.Current.ApiBaseUrl;
    }

    [ObservableProperty] private string _username;
    [ObservableProperty] private string _apiBaseUrl;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _needsSetup;
    [ObservableProperty] private bool _showServer;
    [ObservableProperty] private string _storeName = "Store Manager";
    [ObservableProperty] private string _serverStatus = "Verificando servidor...";

    // Primeiro acesso
    [ObservableProperty] private string _setupStoreName = string.Empty;
    [ObservableProperty] private string _setupAdminName = string.Empty;

    /// <summary>Fecha a janela com sucesso.</summary>
    public event Action? LoggedIn;

    public async Task InitializeAsync()
    {
        try
        {
            var status = await _api.GetAsync<AuthStatusResponse>("/api/auth/status");
            NeedsSetup = status.NeedsSetup;
            StoreName = status.StoreName;
            ServerStatus = $"Conectado (API {status.ApiVersion})";
        }
        catch (OfflineException)
        {
            ServerStatus = "Servidor indisponível: é possível entrar offline com um usuário que já usou este computador.";
            StoreName = _cache.Get<StoreSettingsDto>(CacheKeys.StoreSettings)?.StoreName ?? StoreName;
        }
        catch (ApiException ex)
        {
            ServerStatus = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveServerAsync()
    {
        _settings.Current.ApiBaseUrl = ApiBaseUrl.Trim();
        _settings.Save();
        ShowServer = false;
        ServerStatus = "Verificando servidor...";
        await InitializeAsync();
    }

    public async Task LoginAsync(string password)
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(password))
        {
            Error = "Informe usuário e senha.";
            return;
        }

        IsBusy = true;
        try
        {
            LoginResponse response;
            if (NeedsSetup)
            {
                response = await _api.PostAsync<LoginResponse>("/api/auth/setup",
                    new SetupRequest(SetupStoreName, SetupAdminName, Username, password));
            }
            else
            {
                response = await _api.PostAsync<LoginResponse>("/api/auth/login", new LoginRequest(Username, password));
            }
            _api.Token = response.Token;
            _session.Start(response.User, response.ExpiresAt);
            _cache.RememberUser(Username, password, response.User);
            await _sync.RefreshCatalogAsync();
            Finish();
        }
        catch (OfflineException)
        {
            var user = _cache.VerifyOfflineUser(Username, password);
            if (user is null)
            {
                Error = "Sem conexão com o servidor e este usuário nunca entrou neste computador.";
                return;
            }
            _session.Store = _cache.Get<StoreSettingsDto>(CacheKeys.StoreSettings);
            _session.Start(user, null, offline: true);
            Finish();
        }
        catch (ApiException ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Finish()
    {
        _settings.Current.LastUsername = Username.Trim();
        _settings.Save();
        LoggedIn?.Invoke();
    }
}
