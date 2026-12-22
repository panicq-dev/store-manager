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

    /// <summary>Clientes esperando uma pessoa da loja responder.</summary>
    [ObservableProperty] private int _waitingChats;

    // ---------- Configuração (fica no banco da loja; a chave da loja vai cifrada) ----------
    public string ServerUrl { get => _store.GetSetting("wa.url") is { Length: > 0 } v ? v : AppInfo.WhatsAppServer; set => _store.SetSetting("wa.url", value.Trim().TrimEnd('/')); }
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

    public WhatsAppClient Client() => new(PaymentGateway.Http, ServerUrl, Key);

    /// <summary>Número esperando o código do SMS. Fica aqui para a janela poder ser fechada e aberta no meio.</summary>
    public (string Url, string PhoneId, string Phone)? Waiting { get; private set; }

    /// <summary>Passo 1: manda o código para o telefone da loja. Devolve true se o número já era dela e ficou ligado na hora.</summary>
    public async Task<(bool Connected, string? Warning)> RequestCodeAsync(string url, string phone, bool call)
    {
        var key = WhatsAppClient.NewKey();
        var (phoneId, number, warning) = await new WhatsAppClient(PaymentGateway.Http, url, key)
            .RequestCodeAsync(LicenseService.StoredKey, phone, _store.StoreName, call);
        if (number is null)
        {
            Waiting = (url, phoneId ?? throw new WhatsAppException("O servidor não devolveu o número. Tente de novo."), phone);
            return (false, warning);
        }
        await UseAsync(url, key, number);
        return (true, warning);
    }

    /// <summary>Passo 2: confere o código e começa a receber pedidos.</summary>
    public async Task<string?> ConfirmCodeAsync(string code)
    {
        var (url, phoneId, phone) = Waiting ?? throw new WhatsAppException("Peça o código primeiro.");
        var key = WhatsAppClient.NewKey();
        var (number, warning) = await new WhatsAppClient(PaymentGateway.Http, url, key)
            .ConfirmCodeAsync(LicenseService.StoredKey, phoneId, code, _store.StoreName);
        await UseAsync(url, key, number.Length > 0 ? number : phone);
        return warning;
    }

    public void ForgetCode() => Waiting = null;

    /// <summary>Liga um número de outra conta da Meta, com o token dela. Cria uma chave nova para a loja (a antiga deixa de valer).</summary>
    public async Task<string?> ConnectAsync(string url, string phoneId, string metaToken, string? wabaId)
    {
        var key = WhatsAppClient.NewKey();
        var (number, warning) = await new WhatsAppClient(PaymentGateway.Http, url, key).ConnectAsync(phoneId, metaToken, _store.StoreName, wabaId);
        await UseAsync(url, key, string.IsNullOrWhiteSpace(number) ? phoneId : number);
        return warning;
    }

    private async Task UseAsync(string url, string key, string number)
    {
        ServerUrl = url;
        Key = key;
        Number = number;
        Waiting = null;
        _lastMenu = null;
        await TickAsync();
        Start();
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
        WaitingChats = 0;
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
            // Aceitos aqui cujo aviso não chegou ao servidor: tenta de novo e não mostra como novos.
            foreach (var p in poll.Pedidos.Where(p => AckPending(p.Id)).ToList())
            {
                try { await client.SetStatusAsync(p.Id, "aceito"); _store.SetSetting($"wa.ack.{p.Id}", string.Empty); }
                catch (WhatsAppException ex) when (!ex.Network) { _store.SetSetting($"wa.ack.{p.Id}", string.Empty); }
                poll.Pedidos.Remove(p);
            }
            var arrived = poll.Pedidos.Where(p => Pending.All(x => x.Id != p.Id)).ToList();
            foreach (var gone in Pending.Where(x => poll.Pedidos.All(p => p.Id != x.Id)).ToList()) Pending.Remove(gone);
            foreach (var p in arrived) Pending.Add(p);
            Problem = null;
            var called = poll.Esperando > WaitingChats;
            WaitingChats = poll.Esperando;
            // Toca quando chega e, enquanto ninguém responder, de novo a cada ~30 s.
            if (arrived.Count > 0 || called || (Pending.Count + WaitingChats > 0 && ++_ticks % 4 == 0)) Ring();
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
    /// Aceita: primeiro cria o pedido em aberto no sistema, depois avisa o cliente. Se o servidor recusar, o pedido
    /// criado é desfeito. Se a resposta não vier (internet), o pedido fica e o "aceito" é reenviado sozinho até chegar
    /// (o servidor não manda a mensagem duas vezes).
    /// </summary>
    public async Task<(Sale Sale, string? Warning)> AcceptAsync(WaOrder order, string? userName)
    {
        var sale = WhatsAppMenu.Accept(_store, order, userName);
        _store.SetSetting($"wa.sale.{sale.Id}", order.Id.ToString(CultureInfo.InvariantCulture));
        _store.SetSetting($"wa.ack.{order.Id}", "1");
        Pending.Remove(order);
        try
        {
            var warning = await Client().SetStatusAsync(order.Id, "aceito");
            _store.SetSetting($"wa.ack.{order.Id}", string.Empty);
            return (sale, warning);
        }
        catch (WhatsAppException ex) when (ex.Network)
        {
            return (sale, "A internet falhou ao avisar o cliente. O Vendaí vai tentar de novo sozinho.");
        }
        catch
        {
            _store.SetSetting($"wa.ack.{order.Id}", string.Empty);
            _store.SetSetting($"wa.sale.{sale.Id}", string.Empty);
            _store.CancelSale(sale.Id);
            throw;
        }
    }

    private bool AckPending(long orderId) => _store.GetSetting($"wa.ack.{orderId}") == "1";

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
