using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StoreManager.Core.Data;

namespace StoreManager.Core.Services.WhatsApp;

public sealed class WhatsAppException(string message, bool network = false) : Exception(message)
{
    /// <summary>Sem resposta do robô (fechou, demorou demais): não dá para saber se ele recebeu.</summary>
    public bool Network { get; } = network;
}

/// <summary>Um item do pedido feito pelo WhatsApp (preço já conferido pelo robô).</summary>
public sealed record WaItem(int? Pid, string Nome, string? Opcoes, decimal Preco, int Qtd);

/// <summary>Pedido que chegou pelo WhatsApp e espera a loja aceitar ou recusar.</summary>
public sealed record WaOrder(long Id, int Numero, string Cliente, string? Nome, string Tipo, string? Endereco, string? Pagamento,
    string? Troco, List<WaItem> Itens, decimal Taxa, decimal Total, string Status)
{
    public bool IsDelivery => Tipo == "entrega";
    public string CustomerLabel => string.IsNullOrWhiteSpace(Nome) ? "Cliente do WhatsApp" : Nome!;
    public string PhoneLabel => WhatsAppMenu.Phone(Cliente);
    public string PaymentLabel => (Pagamento switch { "pix" => "Pix", "cartao" => "Cartão", "dinheiro" => "Dinheiro", _ => "A combinar" })
                                  + (string.IsNullOrWhiteSpace(Troco) ? "" : $" (troco para {Troco})");
    public string WhereLabel => IsDelivery ? $"Entrega: {Endereco}" : "Retira no local";
}

/// <summary>
/// Como está o robô. Situacao = parado, ligando, qr (Qr é o que o celular precisa ler), ligado, desligado (o celular tirou o
/// aparelho) ou erro. Cardapio = já recebeu o cardápio. Esperando = clientes à espera de uma pessoa da loja, com o robô calado.
/// </summary>
public sealed record WaPoll(string Situacao, List<WaOrder> Pedidos, int Esperando = 0, bool Cardapio = false, string? Qr = null, string? Numero = null, string? Erro = null);

/// <summary>Conversa com um cliente. Humano = alguém da loja assumiu e o robô está calado.</summary>
public sealed record WaChat(string Cliente, string? Nome, DateTimeOffset Atualizado, int NaoLidas, bool Humano, string? Ultima)
{
    public string Name => string.IsNullOrWhiteSpace(Nome) ? PhoneLabel : Nome!;
    public string PhoneLabel => WhatsAppMenu.Phone(Cliente);
    public string Initial => Name.TrimStart('(', '+')[..1].ToUpperInvariant();
    public string Time => Atualizado.ToLocalTime().ToString("HH:mm");
}

/// <summary>Uma mensagem da conversa. De = cliente, robo ou loja.</summary>
public sealed record WaLine(long Id, string De, string Texto, DateTimeOffset Criado)
{
    public bool FromCustomer => De == "cliente";
    public string Footer => (De switch { "robo" => "Robô · ", "loja" => "Loja · ", _ => "" }) + Criado.ToLocalTime().ToString("HH:mm");
}

public sealed record WaTalk(bool Humano, List<WaLine> Falas);

/// <summary>
/// Conversa com o robô (pasta whatsapp/ do repositório), um programa que roda escondido neste computador enquanto o Vendaí está
/// aberto. Fecha sozinho quando o Vendaí fecha, porque a entrada dele acaba.
/// </summary>
/// <param name="key">Chave de 32 bytes, em base64, que abre os dados do robô.</param>
public sealed class WhatsAppClient(string botFolder, string dataFolder, Func<string> key) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _waiting = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private Process? _bot;
    private int _last;
    private bool _closed;

    /// <summary>Chegou mensagem ou pedido, ou a conexão mudou. Vem de outra thread.</summary>
    public event Action? Changed;

    private Process Bot()
    {
        if (_closed) throw new WhatsAppException("O WhatsApp está desligado neste computador.");
        if (_bot is { HasExited: false }) return _bot;
        _bot?.Dispose();
        Directory.CreateDirectory(dataFolder);
        // O robô só enxerga a pasta dele e a internet: não lê outros arquivos do computador nem abre programas.
        var info = new ProcessStartInfo(Path.Combine(botFolder, "node.exe"),
        [
            "--permission", "--allow-net", $"--allow-fs-read={botFolder}", $"--allow-fs-read={dataFolder}", $"--allow-fs-write={dataFolder}",
            Path.Combine(botFolder, "robo.mjs"), dataFolder,
        ])
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
        };
        // Variáveis do Windows que mudam o Node (NODE_OPTIONS, NODE_TLS_REJECT_UNAUTHORIZED...) não valem para o robô.
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("NODE_", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(name);
        var secret = key();
        try { _bot = Process.Start(info)!; }
        catch (Win32Exception) { throw new WhatsAppException("O robô do WhatsApp não veio nesta instalação. Reinstale o Vendaí."); }
        _ = ReadAsync(_bot);
        // Pela entrada, e não pela linha de comando, que outros programas conseguem ver.
        _bot.StandardInput.WriteLine(JsonSerializer.Serialize(new { pedido = 0, acao = "abrir", chave = secret }));
        return _bot;
    }

    private async Task ReadAsync(Process bot)
    {
        try
        {
            while (await bot.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                var r = JsonSerializer.Deserialize<JsonElement>(line);
                if (r.TryGetProperty("mudou", out _)) Changed?.Invoke();
                else if (r.TryGetProperty("pedido", out var id) && _waiting.TryRemove(id.GetInt32(), out var done)) done.TrySetResult(r);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or JsonException or InvalidOperationException) { }
        foreach (var id in _waiting.Keys)
            if (_waiting.TryRemove(id, out var lost)) lost.TrySetException(new WhatsAppException("O robô do WhatsApp fechou. O Vendaí vai abrir de novo.", network: true));
    }

    private async Task<JsonElement> Send(string action, object? body = null)
    {
        var id = Interlocked.Increment(ref _last);
        var message = body is null ? [] : JsonSerializer.SerializeToNode(body, Json)!.AsObject();
        // O corpo pode ter um "id" próprio (o do pedido): o número desta conversa vai em "pedido".
        message["pedido"] = id;
        message["acao"] = action;
        var done = _waiting[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await _writing.WaitAsync();
            try
            {
                var input = Bot().StandardInput;
                await input.WriteLineAsync(message.ToJsonString());
                await input.FlushAsync();
            }
            finally { _writing.Release(); }
            var r = await done.Task.WaitAsync(TimeSpan.FromSeconds(40));
            return r.TryGetProperty("falhou", out var error) ? throw new WhatsAppException(error.GetString() ?? "Erro no robô.") : r;
        }
        catch (TimeoutException) { throw new WhatsAppException("O robô do WhatsApp demorou demais para responder.", network: true); }
        catch (IOException) { throw new WhatsAppException("O robô do WhatsApp fechou. O Vendaí vai abrir de novo.", network: true); }
        finally { _waiting.TryRemove(id, out _); }
    }

    /// <summary>Deixa o robô abrir de novo depois de um <see cref="Dispose"/>.</summary>
    public void Open() => _closed = false;

    /// <summary>Fecha o robô. O número continua ligado para a próxima vez.</summary>
    public void Dispose()
    {
        _closed = true;
        try { _bot?.StandardInput.Close(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
        _bot = null;
    }

    /// <summary>Conecta ao WhatsApp. Sem número ligado, o QR Code aparece em <see cref="PollAsync"/>.</summary>
    public Task ConnectAsync() => Send("ligar");

    /// <summary>Tira o Vendaí dos aparelhos conectados do celular.</summary>
    public Task LogoutAsync() => Send("sair");

    public Task PublishMenuAsync(object menu) => Send("cardapio", menu);

    public async Task<WaPoll> PollAsync() => (await Send("estado")).Deserialize<WaPoll>(Json) ?? throw new WhatsAppException("Resposta vazia do robô.");

    public async Task<List<WaChat>> ChatsAsync() => (await Send("conversas")).GetProperty("conversas").Deserialize<List<WaChat>>(Json) ?? [];

    /// <summary>As mensagens de um cliente. Marca a conversa como lida.</summary>
    public async Task<WaTalk> TalkAsync(string customer) =>
        (await Send("conversa", new { cliente = customer })).Deserialize<WaTalk>(Json) ?? throw new WhatsAppException("Resposta vazia do robô.");

    /// <summary>true = a loja atende e o robô se cala; false = devolve ao robô.</summary>
    public Task TakeOverAsync(string customer, bool human) => Send("assumir", new { cliente = customer, humano = human });

    /// <summary>Responde como loja. Também assume a conversa.</summary>
    public Task ReplyAsync(string customer, string text) => Send("responder", new { cliente = customer, texto = text });

    /// <summary>aceito, recusado, pronto, saiu ou cancelado. O cliente recebe a mensagem no WhatsApp. Devolve um aviso, se houver.</summary>
    public async Task<string?> SetStatusAsync(long id, string status, string? reason = null)
    {
        var r = await Send("status", new { id, status, motivo = reason });
        if (r.TryGetProperty("repetido", out _)) return "Esse aviso já tinha sido enviado antes. Não mandei de novo.";
        return r.TryGetProperty("aviso", out var a) ? a.GetString() : null;
    }
}

public static class WhatsAppMenu
{
    /// <summary>Cardápio para o robô: categorias com os produtos ativos e a montagem de cada um.</summary>
    public static object Build(StoreService store, bool open, bool delivery, decimal fee)
    {
        var products = store.GetProducts().Where(p => p.Active).ToList();
        var cats = store.GetCategories();
        var groups = products
            .GroupBy(p => p.CategoryId)
            .Select(g => (Cat: cats.FirstOrDefault(c => c.Id == g.Key), Items: g.OrderByDescending(p => p.Popular).ThenBy(p => p.Name).ToList()))
            .OrderBy(g => g.Cat?.SortOrder ?? int.MaxValue).ThenBy(g => g.Cat?.Name)
            .Select(g => new
            {
                nome = g.Cat?.Name ?? "Outros",
                produtos = g.Items.Select(p => new
                {
                    id = p.Id,
                    nome = p.Name,
                    descricao = p.Description,
                    preco = p.Price,
                    grupos = ProductOptions.Parse(p.OptionsJson).Select(o => new
                    {
                        nome = o.Name, min = o.Min, max = o.Max, gratis = o.FreeCount,
                        itens = o.Items.Select(i => new { nome = i.Name, preco = i.Price })
                    })
                })
            })
            .ToList();
        return new { nome = store.StoreName, aberto = open, entrega = delivery, taxa = fee, cardapio = new { categorias = groups } };
    }

    /// <summary>Impressão digital do cardápio, para só reenviar quando mudar.</summary>
    public static string Fingerprint(object menu) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(menu)));

    /// <summary>Configuração que diz que o pedido já virou venda: "1" até o robô saber, depois vazia.</summary>
    public static string AckKey(long orderId) => $"wa.ack.{orderId}";

    /// <summary>
    /// Aceita o pedido: vira um pedido em aberto no sistema, ligado ao cliente (achado ou cadastrado pelo telefone).
    /// </summary>
    public static Sale Accept(StoreService store, WaOrder order, string? userName)
    {
        var phone = order.PhoneLabel;
        var digits = new string(order.Cliente.Where(char.IsDigit).ToArray());
        var known = store.GetCustomers().Select(c => c.Customer)
            .FirstOrDefault(c => c.Phone is { } p && SamePhone(p, digits));
        var name = order.CustomerLabel;
        var customer = known is null
            ? store.SaveCustomer(null, name.Length >= 2 ? name : "Cliente do WhatsApp", phone, order.Endereco, null)
            : order.IsDelivery && !string.IsNullOrWhiteSpace(order.Endereco) && known.Address != order.Endereco
                ? store.SaveCustomer(known.Id, known.Name, known.Phone, order.Endereco, known.Notes)
                : known;

        var lines = order.Itens.Select(i => new SaleLine(i.Pid is { } id && store.GetProducts(true).Any(p => p.Id == id) ? id : null,
            i.Nome, i.Preco, Math.Max(1, i.Qtd), i.Opcoes)).ToList();
        if (order.Taxa > 0) lines.Add(new SaleLine(null, "Taxa de entrega", order.Taxa, 1));
        // O nome é o de quem pediu agora: o telefone pode estar no cadastro com outro nome.
        var label = $"{(string.IsNullOrWhiteSpace(order.Nome) ? customer.Name : order.Nome.Trim())} · WhatsApp #{order.Numero} · {order.PaymentLabel}" + (order.IsDelivery ? $" · {order.Endereco}" : "");
        return store.SaveSale(null, order.IsDelivery ? OrderType.Delivery : OrderType.Retirada, label, lines, 0, userName, customerId: customer.Id,
            onceKey: AckKey(order.Id));
    }

    /// <summary>Casa "(11) 99999-0000" com "5511999990000", com ou sem o 9. O DDD só fica de fora se o cadastro não tiver.</summary>
    private static bool SamePhone(string saved, string whats)
    {
        static (string Ddd, string End) Split(string phone)
        {
            var d = new string(phone.Where(char.IsDigit).ToArray()).TrimStart('0');
            if (d.Length >= 12 && d.StartsWith("55")) d = d[2..];
            return (d.Length >= 10 ? d[..2] : "", d.Length > 8 ? d[^8..] : d);
        }
        var (a, b) = (Split(saved), Split(whats));
        return a.End == b.End && (a.Ddd == "" || b.Ddd == "" || a.Ddd == b.Ddd);
    }

    /// <summary>"5511999990000" vira "(11) 99999-0000".</summary>
    public static string Phone(string number) => number.Length >= 12 && number.StartsWith("55")
        ? $"({number[2..4]}) {number[4..^4]}-{number[^4..]}" : "+" + number;

    public static string Money(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}
