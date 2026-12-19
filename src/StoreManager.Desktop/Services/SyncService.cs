using System.Text.Json;
using System.Windows.Threading;
using StoreManager.Contracts;

namespace StoreManager.Desktop.Services;

/// <summary>Envia as vendas feitas offline quando a conexão volta e mantém o cardápio em cache atualizado.</summary>
public sealed class SyncService
{
    public const string OfflineSaleKind = "offline-sale";

    private readonly ApiClient _api;
    private readonly LocalCache _cache;
    private readonly SessionService _session;
    private readonly DispatcherTimer _timer;
    private bool _running;

    public SyncService(ApiClient api, LocalCache cache, SessionService session)
    {
        _api = api;
        _cache = cache;
        _session = session;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += async (_, _) => await SyncAsync();
        _api.ConnectivityChanged += online =>
        {
            if (online) _ = SyncAsync();
        };
    }

    public int PendingCount { get; private set; }
    public string? LastError { get; private set; }
    public event Action? StatusChanged;

    public void Start()
    {
        PendingCount = _cache.PendingCount();
        _timer.Start();
        _ = SyncAsync();
    }

    public void Stop() => _timer.Stop();

    public void EnqueueOfflineSale(OfflineSaleRequest sale)
    {
        _cache.Enqueue(OfflineSaleKind, sale);
        PendingCount = _cache.PendingCount();
        StatusChanged?.Invoke();
    }

    public async Task SyncAsync()
    {
        if (_running || !_session.IsLoggedIn || _api.Token is null) return;
        _running = true;
        try
        {
            foreach (var entry in _cache.PendingOutbox())
            {
                try
                {
                    if (entry.Kind == OfflineSaleKind)
                    {
                        var sale = JsonSerializer.Deserialize<OfflineSaleRequest>(entry.Payload, ApiClient.JsonOptions)!;
                        await _api.PostAsync<OrderDto>("/api/orders/sync", sale);
                    }
                    _cache.Remove(entry.Id);
                    LastError = null;
                }
                catch (OfflineException)
                {
                    break; // continua sem conexão: tenta no próximo ciclo
                }
                catch (ApiException ex) when (ex.IsUnauthorized)
                {
                    LastError = "Entre novamente para sincronizar as vendas offline.";
                    break;
                }
                catch (ApiException ex)
                {
                    _cache.MarkFailed(entry.Id, ex.Message);
                    LastError = $"Venda offline recusada: {ex.Message}";
                }
            }

            await RefreshCatalogAsync();
        }
        finally
        {
            PendingCount = _cache.PendingCount();
            _running = false;
            StatusChanged?.Invoke();
        }
    }

    public async Task<CatalogResponse?> RefreshCatalogAsync()
    {
        try
        {
            var catalog = await _api.GetAsync<CatalogResponse>("/api/catalog");
            _cache.Set(CacheKeys.Catalog, catalog);
            var settings = await _api.GetAsync<StoreSettingsDto>("/api/settings");
            _cache.Set(CacheKeys.StoreSettings, settings);
            _session.Store = settings;
            return catalog;
        }
        catch (Exception ex) when (ex is OfflineException or ApiException)
        {
            return null;
        }
    }
}
