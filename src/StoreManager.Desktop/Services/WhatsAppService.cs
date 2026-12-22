using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Media;
using System.Security.Cryptography;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Core.Services.WhatsApp;

namespace StoreManager.Desktop.Services;

/// <summary>
/// Pedidos pelo WhatsApp: com o sistema aberto, manda o cardápio para o robô assim que ele muda e busca pedidos
/// assim que o robô avisa. O relógio só cobre um aviso perdido. Pedido novo toca um som até alguém aceitar ou recusar.
/// </summary>
public sealed partial class WhatsAppService : ObservableObject
{
    private readonly StoreService _store;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(8) };
    private string? _lastMenu;
    private bool _busy;
    private int _ticks;
    private int _offline;
    private bool _again;
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly HashSet<long> _accepting = [];

    public WhatsAppService(StoreService store)
    {
        _store = store;
        _timer.Tick += async (_, _) => await TickAsync();
        _soon.Tick += async (_, _) => { _soon.Stop(); await TickAsync(); };
        Client = new(Path.Combine(AppContext.BaseDirectory, "whatsapp"), Path.Combine(AppPaths.Folder, "whatsapp"), BotKey);
        Client.Changed += SyncSoon;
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

    public WhatsAppClient Client { get; }

    /// <summary>Acabou de buscar novidades no robô.</summary>
    public event Action? Synced;

    /// <summary>Junta avisos seguidos num só. Pode vir de qualquer thread.</summary>
    private void SyncSoon() => _soon.Dispatcher.BeginInvoke(() => { if (_timer.IsEnabled) _soon.Start(); });

    /// <summary>Chave dos dados do robô, presa ao usuário do Windows. Fora do banco da loja, para uma cópia dele não levar a chave junto.</summary>
    private static string BotKey()
    {
        var file = Path.Combine(AppPaths.Folder, "whatsapp", "chave");
        if (File.Exists(file) && Secrets.Unprotect(File.ReadAllText(file)) is { Length: > 0 } saved) return saved;
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        File.WriteAllText(file, Secrets.Protect(key));
        return key;
    }

    /// <summary>
    /// Um passo para ligar o número: a janela chama a cada segundo e mostra o QR Code. O WhatsApp troca o código de tempos em tempos.
    /// Quando o celular lê, começa a receber pedidos.
    /// </summary>
    public async Task<WaPoll> PairAsync()
    {
        Client.Open();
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
        _soon.Stop();
        _store.Changed -= SyncSoon;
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
        Client.Open();
        _store.Changed -= SyncSoon;
        _store.Changed += SyncSoon;
        _timer.Start();
        _ = TickAsync();
    }

    /// <summary>Para de atender (saiu da conta ou fechou). O número continua ligado para a próxima vez.</summary>
    public void Stop()
    {
        _timer.Stop();
        _soon.Stop();
        _store.Changed -= SyncSoon;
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
        if (!Connected) return;
        if (_busy) { _again = true; return; }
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
                if (_accepting.Contains(p.Id)) { poll.Pedidos.Remove(p); continue; }
                try { await Client.SetStatusAsync(p.Id, "aceito"); _store.SetSetting(WhatsAppMenu.AckKey(p.Id), string.Empty); }
                catch (WhatsAppException ex) when (!ex.Network) { _store.SetSetting(WhatsAppMenu.AckKey(p.Id), string.Empty); }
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
            Synced?.Invoke();
            if (arrived.Count > 0 || called || (Pending.Count + WaitingChats > 0 && ++_ticks % 4 == 0)) Ring();
        }
        catch (Exception ex)
        {
            Problem = ex is WhatsAppException ? ex.Message : "Erro no WhatsApp: " + ex.Message;
        }
        finally
        {
            _busy = false;
            if (_again) { _again = false; SyncSoon(); }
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
        _accepting.Add(order.Id);
        Sale? sale = null;
        try
        {
            sale = WhatsAppMenu.Accept(_store, order, userName);
            _store.SetSetting($"wa.sale.{sale.Id}", order.Id.ToString(CultureInfo.InvariantCulture));
            Pending.Remove(order);
            var warning = await Client.SetStatusAsync(order.Id, "aceito");
            _store.SetSetting(WhatsAppMenu.AckKey(order.Id), string.Empty);
            return (sale, warning);
        }
        catch (WhatsAppException ex) when (ex.Network)
        {
            return (sale!, "O robô não respondeu. O Vendaí vai tentar de novo sozinho.");
        }
        catch when (sale is not null)
        {
            _store.SetSetting(WhatsAppMenu.AckKey(order.Id), string.Empty);
            _store.SetSetting($"wa.sale.{sale.Id}", string.Empty);
            _store.CancelSale(sale.Id);
            throw;
        }
        finally { _accepting.Remove(order.Id); }
    }

    private bool AckPending(long orderId) => _store.GetSetting(WhatsAppMenu.AckKey(orderId)) == "1";

    /// <summary>Pedido do WhatsApp ligado a esta venda (para avisar "pronto" ou "saiu para entrega").</summary>
    public long? OrderIdOf(int saleId) =>
        long.TryParse(_store.GetSetting($"wa.sale.{saleId}"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>pronto, saiu ou cancelado. Devolve um aviso se a mensagem não chegou ao cliente.</summary>
    public Task<string?> NotifyAsync(long orderId, string status) => Client.SetStatusAsync(orderId, status);

    public async Task<string?> RefuseAsync(WaOrder order, string? reason)
    {
        var warning = await Client.SetStatusAsync(order.Id, "recusado", reason);
        Pending.Remove(order);
        return warning;
    }
}
