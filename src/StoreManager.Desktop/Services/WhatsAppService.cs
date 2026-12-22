using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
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
    private bool _busy;
    private int _ticks;
    private int _offline;

    public WhatsAppService(StoreService store)
    {
        _store = store;
        _timer.Tick += async (_, _) => await TickAsync();
    }

    public ObservableCollection<WaOrder> Pending { get; } = [];

    /// <summary>O que está impedindo o robô de atender (vazio = tudo certo).</summary>
    [ObservableProperty] private string? _problem;

    /// <summary>Clientes esperando uma pessoa da loja responder.</summary>
    [ObservableProperty] private int _waitingChats;

    // ---------- Configuração (fica no banco da loja) ----------
    public string Number { get => _store.GetSetting("wa.number"); set => _store.SetSetting("wa.number", value); }
    public bool Open { get => _store.GetSetting("wa.open", "1") == "1"; set { _store.SetSetting("wa.open", value ? "1" : "0"); _lastMenu = null; } }
    public bool Delivery { get => _store.GetSetting("wa.delivery", "1") == "1"; set { _store.SetSetting("wa.delivery", value ? "1" : "0"); _lastMenu = null; } }
    public decimal Fee
    {
        get => decimal.TryParse(_store.GetSetting("wa.fee"), NumberStyles.Number, CultureInfo.InvariantCulture, out var f) ? f : 0;
        set { _store.SetSetting("wa.fee", Math.Max(0, value).ToString(CultureInfo.InvariantCulture)); _lastMenu = null; }
    }

    /// <summary>O celular da loja já leu o QR Code neste computador.</summary>
    public bool Connected { get => _store.GetSetting("wa.on") == "1"; private set => _store.SetSetting("wa.on", value ? "1" : "0"); }

    public WhatsAppClient Client { get; } = new(Path.Combine(AppContext.BaseDirectory, "whatsapp"), Path.Combine(AppPaths.Folder, "whatsapp"));

    /// <summary>
    /// Um passo para ligar o número: a janela chama a cada segundo e mostra o QR Code. O WhatsApp troca o código de tempos em tempos.
    /// Quando o celular lê, começa a receber pedidos.
    /// </summary>
    public async Task<WaPoll> PairAsync()
    {
        var state = await Client.PollAsync();
        if (state.Situacao is "parado" or "desligado") await Client.ConnectAsync();
        if (state.Situacao != "ligado") return state;
        Number = WhatsAppMenu.Phone(state.Numero ?? "");
        Connected = true;
        Start();
        await TickAsync();
        return state;
    }

    public async Task DisconnectAsync()
    {
        _timer.Stop();
        try { await Client.LogoutAsync(); }
        finally
        {
            Connected = false;
            Pending.Clear();
            WaitingChats = 0;
            Problem = null;
            Client.Dispose();
        }
    }

    public void Start()
    {
        if (!Connected) return;
        _timer.Start();
        _ = TickAsync();
    }

    /// <summary>Para de atender (saiu da conta ou fechou). O número continua ligado para a próxima vez.</summary>
    public void Stop()
    {
        _timer.Stop();
        Client.Dispose();
    }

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
            var poll = await Client.PollAsync();
            // O cardápio vai antes de conectar, para o robô já saber responder as primeiras mensagens.
            var menu = WhatsAppMenu.Build(_store, Open, Delivery, Fee);
            var print = WhatsAppMenu.Fingerprint(menu);
            if (print != _lastMenu || !poll.Cardapio)
            {
                await Client.PublishMenuAsync(menu);
                _lastMenu = print;
            }
            if (poll.Situacao == "parado") await Client.ConnectAsync();
            // Aceitos aqui cujo aviso não chegou ao robô: tenta de novo e não mostra como novos.
            foreach (var p in poll.Pedidos.Where(p => AckPending(p.Id)).ToList())
            {
                try { await Client.SetStatusAsync(p.Id, "aceito"); _store.SetSetting($"wa.ack.{p.Id}", string.Empty); }
                catch (WhatsAppException ex) when (!ex.Network) { _store.SetSetting($"wa.ack.{p.Id}", string.Empty); }
                poll.Pedidos.Remove(p);
            }
            var arrived = poll.Pedidos.Where(p => Pending.All(x => x.Id != p.Id)).ToList();
            foreach (var gone in Pending.Where(x => poll.Pedidos.All(p => p.Id != x.Id)).ToList()) Pending.Remove(gone);
            foreach (var p in arrived) Pending.Add(p);
            _offline = poll.Situacao == "ligado" ? 0 : _offline + 1;
            Problem = poll.Situacao switch
            {
                // Sem ninguém no celular lendo o QR Code não adianta insistir.
                "desligado" or "qr" => "O celular desligou o robô do WhatsApp. Leia o QR Code de novo.",
                "erro" => poll.Erro,
                _ => _offline > 3 ? "Sem conexão com o WhatsApp. Confira a internet." : null,
            };
            if (poll.Situacao is "desligado" or "qr") { Connected = false; Stop(); }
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
    /// Aceita: primeiro cria o pedido em aberto no sistema, depois avisa o cliente. Se o robô recusar, o pedido
    /// criado é desfeito. Se a resposta não vier, o pedido fica e o "aceito" é reenviado sozinho até chegar
    /// (o robô não manda a mensagem duas vezes).
    /// </summary>
    public async Task<(Sale Sale, string? Warning)> AcceptAsync(WaOrder order, string? userName)
    {
        var sale = WhatsAppMenu.Accept(_store, order, userName);
        _store.SetSetting($"wa.sale.{sale.Id}", order.Id.ToString(CultureInfo.InvariantCulture));
        _store.SetSetting($"wa.ack.{order.Id}", "1");
        Pending.Remove(order);
        try
        {
            var warning = await Client.SetStatusAsync(order.Id, "aceito");
            _store.SetSetting($"wa.ack.{order.Id}", string.Empty);
            return (sale, warning);
        }
        catch (WhatsAppException ex) when (ex.Network)
        {
            return (sale, "O robô não respondeu. O Vendaí vai tentar de novo sozinho.");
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
    public Task<string?> NotifyAsync(long orderId, string status) => Client.SetStatusAsync(orderId, status);

    public async Task<string?> RefuseAsync(WaOrder order, string? reason)
    {
        var warning = await Client.SetStatusAsync(order.Id, "recusado", reason);
        Pending.Remove(order);
        return warning;
    }
}
