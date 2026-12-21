using System.Collections.ObjectModel;
using System.Globalization;
using System.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Core.Services.WhatsApp;

namespace StoreManager.Desktop.Services;

/// <summary>
/// Pedidos pelo WhatsApp: com o sistema aberto, manda o cardápio para o robô quando ele muda e busca pedidos novos
/// a cada poucos segundos. Pedido novo toca um som até alguém aceitar ou recusar.
/// </summary>
public sealed partial class WhatsAppService : ObservableObject
{
    private readonly StoreService _store;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(8) };
    private string? _lastMenu;
    private DateTime _lastMenuAt;
    private bool _busy;
    private int _ticks;

    public WhatsAppService(StoreService store)
    {
        _store = store;
        _timer.Tick += async (_, _) => await TickAsync();
    }

    public ObservableCollection<WaOrder> Pending { get; } = [];

    /// <summary>Problema na última conversa com o servidor (vazio = tudo certo).</summary>
    [ObservableProperty] private string? _problem;

    // ---------- Configuração (fica no banco da loja; a chave da loja vai cifrada) ----------
    public string ServerUrl { get => _store.GetSetting("wa.url"); set => _store.SetSetting("wa.url", value.Trim().TrimEnd('/')); }
    public string Number { get => _store.GetSetting("wa.number"); set => _store.SetSetting("wa.number", value); }
    public bool Open { get => _store.GetSetting("wa.open", "1") == "1"; set { _store.SetSetting("wa.open", value ? "1" : "0"); _lastMenu = null; } }
    public bool Delivery { get => _store.GetSetting("wa.delivery", "1") == "1"; set { _store.SetSetting("wa.delivery", value ? "1" : "0"); _lastMenu = null; } }
    public decimal Fee
    {
        get => decimal.TryParse(_store.GetSetting("wa.fee"), NumberStyles.Number, CultureInfo.InvariantCulture, out var f) ? f : 0;
        set { _store.SetSetting("wa.fee", Math.Max(0, value).ToString(CultureInfo.InvariantCulture)); _lastMenu = null; }
    }

    private string Key
    {
        get => _store.GetSetting("wa.key") is { Length: > 0 } v ? Secrets.Unprotect(v) : string.Empty;
        set => _store.SetSetting("wa.key", value.Length == 0 ? string.Empty : Secrets.Protect(value));
    }

    public bool Connected => ServerUrl.Length > 0 && Key.Length > 0 && Number.Length > 0;

    private WhatsAppClient Client(string? key = null) => new(PaymentGateway.Http, ServerUrl, key ?? Key);

    /// <summary>Liga o número da Meta a esta loja. Cria uma chave nova para a loja (a antiga deixa de valer).</summary>
    public async Task<string> ConnectAsync(string url, string phoneId, string metaToken)
    {
        var key = WhatsAppClient.NewKey();
        var old = ServerUrl;
        ServerUrl = url;
        try
        {
            var number = await Client(key).ConnectAsync(phoneId, metaToken, _store.StoreName);
            Key = key;
            Number = string.IsNullOrWhiteSpace(number) ? phoneId : number;
            _lastMenu = null;
            await TickAsync();
            Start();
            return Number;
        }
        catch
        {
            ServerUrl = old;
            throw;
        }
    }

    public async Task DisconnectAsync()
    {
        Stop();
        // Avisa o robô que a loja fechou, para ele não anotar pedido que ninguém vai ver.
        try { if (Connected) await Client().PublishMenuAsync(WhatsAppMenu.Build(_store, false, Delivery, Fee)); }
        catch (WhatsAppException) { }
        Key = string.Empty;
        Number = string.Empty;
        Pending.Clear();
        Problem = null;
    }

    public void Start()
    {
        if (Connected) _timer.Start();
    }

    public void Stop() => _timer.Stop();

    /// <summary>Manda o cardápio agora (ex.: depois de mudar "recebendo pedidos").</summary>
    public Task RefreshAsync()
    {
        _lastMenu = null;
        return TickAsync();
    }

    private async Task TickAsync()
    {
        if (_busy || !Connected) return;
        _busy = true;
        try
        {
            var client = Client();
            var menu = WhatsAppMenu.Build(_store, Open, Delivery, Fee);
            var print = WhatsAppMenu.Fingerprint(menu);
            if (print != _lastMenu || DateTime.Now - _lastMenuAt > TimeSpan.FromMinutes(10))
            {
                await client.PublishMenuAsync(menu);
                _lastMenu = print;
                _lastMenuAt = DateTime.Now;
            }
            var poll = await client.PollAsync();
            var arrived = poll.Pedidos.Where(p => Pending.All(x => x.Id != p.Id)).ToList();
            foreach (var gone in Pending.Where(x => poll.Pedidos.All(p => p.Id != x.Id)).ToList()) Pending.Remove(gone);
            foreach (var p in arrived) Pending.Add(p);
            Problem = null;
            // Toca quando chega e, enquanto ninguém responder, de novo a cada ~30 s.
            if (arrived.Count > 0 || (Pending.Count > 0 && ++_ticks % 4 == 0)) Ring();
        }
        catch (Exception ex)
        {
            Problem = ex is WhatsAppException ? ex.Message : "Erro no WhatsApp: " + ex.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    private static void Ring()
    {
        SystemSounds.Exclamation.Play();
    }

    /// <summary>
    /// Aceita: primeiro cria o pedido em aberto no sistema, depois avisa o cliente. Se o aviso não sair por falta de
    /// conexão, o pedido criado é desfeito (o cliente não fica com um "sim" que a loja não tem).
    /// </summary>
    public async Task<(Sale Sale, string? Warning)> AcceptAsync(WaOrder order, string? userName)
    {
        var sale = WhatsAppMenu.Accept(_store, order, userName);
        string? warning;
        try
        {
            warning = await Client().SetStatusAsync(order.Id, "aceito");
        }
        catch
        {
            _store.CancelSale(sale.Id);
            throw;
        }
        _store.SetSetting($"wa.sale.{sale.Id}", order.Id.ToString(CultureInfo.InvariantCulture));
        Pending.Remove(order);
        return (sale, warning);
    }

    /// <summary>Pedido do WhatsApp ligado a esta venda (para avisar "pronto" ou "saiu para entrega").</summary>
    public long? OrderIdOf(int saleId) =>
        long.TryParse(_store.GetSetting($"wa.sale.{saleId}"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>pronto ou saiu. Devolve um aviso se a mensagem não chegou ao cliente.</summary>
    public Task<string?> NotifyAsync(long orderId, string status) => Client().SetStatusAsync(orderId, status);

    public async Task<string?> RefuseAsync(WaOrder order, string? reason)
    {
        var warning = await Client().SetStatusAsync(order.Id, "recusado", reason);
        Pending.Remove(order);
        return warning;
    }
}
