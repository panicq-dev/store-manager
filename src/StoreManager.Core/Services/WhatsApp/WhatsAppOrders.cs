using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using StoreManager.Core.Data;

namespace StoreManager.Core.Services.WhatsApp;

public sealed class WhatsAppException(string message, bool network = false) : Exception(message)
{
    /// <summary>Sem resposta do servidor (internet caiu, demorou demais): não dá para saber se ele recebeu.</summary>
    public bool Network { get; } = network;
}

/// <summary>Um item do pedido feito pelo WhatsApp (preço já conferido pelo servidor).</summary>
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

public sealed record WaShop(string Nome, string? Numero, bool Aberto);

/// <summary>Esperando = clientes que escreveram e esperam uma pessoa da loja, com o robô calado.</summary>
public sealed record WaPoll(WaShop Loja, List<WaOrder> Pedidos, int Esperando = 0);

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

/// <summary>Conversa com o servidor do robô (pasta whatsapp/ do repositório, publicado na Vercel).</summary>
public sealed class WhatsAppClient(HttpClient http, string baseUrl, string key)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString, // o Postgres manda numeric e bigint como texto
    };

    public static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private HttpRequestMessage Request(HttpMethod method, string query, object? body = null)
    {
        var url = baseUrl.TrimEnd('/') + "/api/loja" + query;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https")
            throw new WhatsAppException("O endereço do servidor precisa começar com https://");
        var req = new HttpRequestMessage(method, uri);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null) req.Content = JsonContent.Create(body, options: Json);
        return req;
    }

    private async Task<JsonElement> Send(HttpRequestMessage req, CancellationToken ct)
    {
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new WhatsAppException("Sem conexão com o servidor do WhatsApp. Confira a internet.", network: true);
        }
        using (res)
        {
            JsonElement body;
            try { body = await res.Content.ReadFromJsonAsync<JsonElement>(Json, ct); }
            catch (JsonException) { throw new WhatsAppException($"O servidor respondeu algo estranho ({(int)res.StatusCode}). Confira o endereço."); }
            if (!res.IsSuccessStatusCode)
                throw new WhatsAppException(body.TryGetProperty("erro", out var e) ? e.GetString() ?? "Erro no servidor." : $"Erro no servidor ({(int)res.StatusCode}).");
            return body;
        }
    }

    /// <summary>Liga o número da Meta a esta loja. Devolve o número de telefone e um aviso, se algo ficou faltando.</summary>
    public async Task<(string Number, string? Warning)> ConnectAsync(string phoneId, string metaToken, string storeName, string? wabaId = null,
        CancellationToken ct = default)
    {
        var r = await Send(Request(HttpMethod.Post, "?acao=conectar",
            new { phone_id = phoneId.Trim(), wa_token = metaToken.Trim(), nome = storeName, waba_id = wabaId?.Trim() }), ct);
        return (Str(r, "numero") ?? "", Str(r, "aviso"));
    }

    /// <summary>
    /// Cadastra o telefone da loja e pede o código por SMS ou ligação. Devolve o ID do número; se ele já era desta loja,
    /// liga na hora e devolve também o número.
    /// </summary>
    public async Task<(string? PhoneId, string? Number, string? Warning)> RequestCodeAsync(string license, string phone, string storeName, bool call,
        CancellationToken ct = default)
    {
        var r = await Send(Request(HttpMethod.Post, "?acao=numero", new { licenca = license, telefone = phone, nome = storeName, ligacao = call }), ct);
        return (Str(r, "phone_id"), Str(r, "numero"), Str(r, "aviso"));
    }

    /// <summary>Confere o código recebido no telefone e liga o número a esta loja.</summary>
    public async Task<(string Number, string? Warning)> ConfirmCodeAsync(string license, string phoneId, string code, string storeName, CancellationToken ct = default)
    {
        var r = await Send(Request(HttpMethod.Post, "?acao=codigo", new { licenca = license, phone_id = phoneId, codigo = code, nome = storeName }), ct);
        return (Str(r, "numero") ?? "", Str(r, "aviso"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public Task PublishMenuAsync(object menu, CancellationToken ct = default) => Send(Request(HttpMethod.Post, "?acao=cardapio", menu), ct);

    public async Task<WaPoll> PollAsync(CancellationToken ct = default)
    {
        var r = await Send(Request(HttpMethod.Get, ""), ct);
        return r.Deserialize<WaPoll>(Json) ?? throw new WhatsAppException("Resposta vazia do servidor.");
    }

    public async Task<List<WaChat>> ChatsAsync(CancellationToken ct = default) =>
        (await Send(Request(HttpMethod.Post, "?acao=conversas", new { }), ct)).GetProperty("conversas").Deserialize<List<WaChat>>(Json) ?? [];

    /// <summary>As mensagens de um cliente. Marca a conversa como lida.</summary>
    public async Task<WaTalk> TalkAsync(string customer, CancellationToken ct = default) =>
        (await Send(Request(HttpMethod.Post, "?acao=conversa", new { cliente = customer }), ct)).Deserialize<WaTalk>(Json)
        ?? throw new WhatsAppException("Resposta vazia do servidor.");

    /// <summary>true = a loja atende e o robô se cala; false = devolve ao robô.</summary>
    public Task TakeOverAsync(string customer, bool human, CancellationToken ct = default) =>
        Send(Request(HttpMethod.Post, "?acao=assumir", new { cliente = customer, humano = human }), ct);

    /// <summary>Responde como loja. Também assume a conversa.</summary>
    public Task ReplyAsync(string customer, string text, CancellationToken ct = default) =>
        Send(Request(HttpMethod.Post, "?acao=responder", new { cliente = customer, texto = text }), ct);

    /// <summary>aceito, recusado, pronto ou saiu. O cliente recebe a mensagem no WhatsApp. Devolve um aviso, se houver.</summary>
    public async Task<string?> SetStatusAsync(long id, string status, string? reason = null, CancellationToken ct = default)
    {
        var r = await Send(Request(HttpMethod.Post, "?acao=status", new { id, status, motivo = reason }), ct);
        if (r.TryGetProperty("repetido", out var rep) && rep.ValueKind == JsonValueKind.True)
            return "Esse aviso já tinha sido enviado antes. Não mandei de novo para não cobrar outra mensagem.";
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

    /// <summary>
    /// Aceita o pedido: vira um pedido em aberto no sistema, ligado ao cliente (achado ou cadastrado pelo telefone).
    /// </summary>
    public static Sale Accept(StoreService store, WaOrder order, string? userName)
    {
        var phone = order.PhoneLabel;
        var digits = new string(order.Cliente.Where(char.IsDigit).ToArray());
        var known = store.GetCustomers().Select(c => c.Customer)
            .FirstOrDefault(c => c.Phone is { } p && Tail(p) == Tail(digits));
        var name = order.CustomerLabel;
        var customer = known is null
            ? store.SaveCustomer(null, name.Length >= 2 ? name : "Cliente do WhatsApp", phone, order.Endereco, null)
            : order.IsDelivery && !string.IsNullOrWhiteSpace(order.Endereco) && known.Address != order.Endereco
                ? store.SaveCustomer(known.Id, known.Name, known.Phone, order.Endereco, known.Notes)
                : known;

        var lines = order.Itens.Select(i => new SaleLine(i.Pid is { } id && store.GetProducts(true).Any(p => p.Id == id) ? id : null,
            i.Nome, i.Preco, Math.Max(1, i.Qtd), i.Opcoes)).ToList();
        if (order.Taxa > 0) lines.Add(new SaleLine(null, "Taxa de entrega", order.Taxa, 1));
        var label = $"{customer.Name} · WhatsApp #{order.Numero} · {order.PaymentLabel}" + (order.IsDelivery ? $" · {order.Endereco}" : "");
        return store.SaveSale(null, order.IsDelivery ? OrderType.Delivery : OrderType.Retirada, label, lines, 0, userName, customerId: customer.Id);
    }

    /// <summary>Últimos 8 dígitos: casa "(11) 99999-0000" com "5511999990000".</summary>
    private static string Tail(string phone)
    {
        var d = new string(phone.Where(char.IsDigit).ToArray());
        return d.Length > 8 ? d[^8..] : d;
    }

    /// <summary>"5511999990000" vira "(11) 99999-0000".</summary>
    public static string Phone(string number) => number.Length >= 12 && number.StartsWith("55")
        ? $"({number[2..4]}) {number[4..^4]}-{number[^4..]}" : "+" + number;

    public static string Money(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}
