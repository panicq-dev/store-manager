using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QRCoder;

namespace StoreManager.Core.Services.Payments;

/// <summary>Em que pé está um pagamento feito pela integração.</summary>
public enum PaymentState { Aguardando, NaMaquininha, Aprovado, Recusado, Cancelado, Expirado }

public enum CardKind { Credito, Debito }

/// <summary>Erro da integração, com mensagem para mostrar na tela.</summary>
public sealed class PaymentException(string message) : Exception(message);

/// <summary>Cobrança Pix criada: o QR Code para mostrar na tela e o "copia e cola".</summary>
public sealed record PixCharge(string Id, string CopyPaste, byte[] QrPng, DateTime ExpiresAt);

public sealed record PaymentStatus(PaymentState State, string? Detail = null)
{
    public bool Finished => State is not (PaymentState.Aguardando or PaymentState.NaMaquininha);
}

public sealed record Terminal(string Id, string? OperatingMode)
{
    /// <summary>Ex.: "NEWLAND_N950__N950NCB801293324" vira "N950 · ...293324".</summary>
    public string Display
    {
        get
        {
            var parts = Id.Split("__");
            var model = parts[0].Split('_').Last();
            var serial = parts.Length > 1 ? parts[1] : Id;
            return $"{model} · final {serial[^Math.Min(6, serial.Length)..]}";
        }
    }

    public bool IsPdv => string.Equals(OperatingMode, "PDV", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Quem gera Pix com QR Code na tela.</summary>
public interface IPixProvider
{
    string Name { get; }
    Task<PixCharge> CreatePixAsync(decimal amount, string description, string reference, CancellationToken ct = default);
    Task<PaymentStatus> GetPixStatusAsync(string id, CancellationToken ct = default);
    Task CancelPixAsync(string id, CancellationToken ct = default);
}

/// <summary>Quem manda a cobrança do cartão direto para a maquininha.</summary>
public interface ICardTerminalProvider
{
    string Name { get; }
    Task<string> SendToTerminalAsync(decimal amount, string reference, CardKind kind, CancellationToken ct = default);
    Task<PaymentStatus> GetCardStatusAsync(string id, CancellationToken ct = default);
    Task CancelCardAsync(string id, CancellationToken ct = default);
}

public static class Qr
{
    public static byte[] Png(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(12);
    }
}

/// <summary>Base comum: JSON, token e mensagens de erro legíveis.</summary>
public abstract class PaymentApi(HttpClient http, string token)
{
    protected static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    protected abstract string Company { get; }

    protected async Task<JsonNode> SendAsync(HttpMethod method, string url, JsonNode? body, CancellationToken ct, bool idempotent = false)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new PaymentException($"Falta a chave de acesso do {Company}. Coloque em Configurações (engrenagem) > Maquininha e Pix.");
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (idempotent) request.Headers.Add("X-Idempotency-Key", Guid.NewGuid().ToString());
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException)
        {
            throw new PaymentException($"Sem conexão com o {Company}. Confira a internet e tente de novo.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PaymentException($"O {Company} demorou para responder. Tente de novo.");
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            JsonNode? json = null;
            try { json = string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text); }
            catch (JsonException) { }

            if (response.IsSuccessStatusCode) return json ?? new JsonObject();
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new PaymentException($"O {Company} recusou a chave de acesso. Confira em Configurações (engrenagem) > Maquininha e Pix.");
            throw new PaymentException($"O {Company} respondeu com erro: {ErrorText(json) ?? ((int)response.StatusCode).ToString()}");
        }
    }

    /// <summary>Tira a mensagem de erro do JSON (cada empresa usa um formato).</summary>
    private static string? ErrorText(JsonNode? json)
    {
        if (json is null) return null;
        if (json["error_messages"] is JsonArray pb && pb.Count > 0)
            return string.Join("; ", pb.Select(e => e?["description"]?.ToString() ?? e?["message"]?.ToString()).Where(t => t is not null));
        if (json["errors"] is JsonArray mp && mp.Count > 0)
            return string.Join("; ", mp.Select(e => e?["message"]?.ToString() ?? e?["details"]?.ToString()).Where(t => t is not null));
        if (json["cause"] is JsonArray cause && cause.Count > 0)
            return string.Join("; ", cause.Select(e => e?["description"]?.ToString()).Where(t => t is not null));
        return json["message"]?.ToString() ?? json["error"]?.ToString();
    }

    protected static string Money(decimal value) => value.ToString("0.00", Inv);
}

/// <summary>
/// Mercado Pago: Pix pela API de pagamentos e cartão pela API de Orders da Point
/// (a maquininha precisa estar no modo PDV, ligada à mesma conta).
/// </summary>
public sealed class MercadoPagoClient(HttpClient http, string accessToken, string payerEmail, string? terminalId)
    : PaymentApi(http, accessToken), IPixProvider, ICardTerminalProvider
{
    private const string Api = "https://api.mercadopago.com";

    public string Name => "Mercado Pago";
    protected override string Company => "Mercado Pago";

    public async Task<PixCharge> CreatePixAsync(decimal amount, string description, string reference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(payerEmail))
            throw new PaymentException("Coloque um e-mail em Configurações (engrenagem) > Maquininha e Pix. O Mercado Pago pede um para gerar o Pix.");
        var expires = DateTimeOffset.Now.AddMinutes(15);
        var body = new JsonObject
        {
            ["transaction_amount"] = Math.Round(amount, 2),
            ["description"] = description,
            ["payment_method_id"] = "pix",
            ["external_reference"] = reference,
            ["date_of_expiration"] = expires.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", Inv),
            ["payer"] = new JsonObject { ["email"] = payerEmail.Trim() }
        };
        var json = await SendAsync(HttpMethod.Post, $"{Api}/v1/payments", body, ct, idempotent: true);
        var data = json["point_of_interaction"]?["transaction_data"];
        var code = data?["qr_code"]?.ToString();
        if (string.IsNullOrEmpty(code)) throw new PaymentException("O Mercado Pago não devolveu o QR Code do Pix. Confira se a conta tem chave Pix cadastrada.");
        var png = data?["qr_code_base64"]?.ToString() is { Length: > 0 } b64 ? Convert.FromBase64String(b64) : Qr.Png(code);
        return new PixCharge(json["id"]!.ToString(), code, png, expires.LocalDateTime);
    }

    public async Task<PaymentStatus> GetPixStatusAsync(string id, CancellationToken ct = default)
    {
        var json = await SendAsync(HttpMethod.Get, $"{Api}/v1/payments/{Uri.EscapeDataString(id)}", null, ct);
        return json["status"]?.ToString() switch
        {
            "approved" or "authorized" => new(PaymentState.Aprovado),
            "rejected" => new(PaymentState.Recusado, json["status_detail"]?.ToString()),
            "cancelled" or "refunded" or "charged_back" => new(PaymentState.Cancelado),
            _ => new(PaymentState.Aguardando)
        };
    }

    public Task CancelPixAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"{Api}/v1/payments/{Uri.EscapeDataString(id)}", new JsonObject { ["status"] = "cancelled" }, ct);

    // ----- Maquininha Point -----

    public async Task<List<Terminal>> ListTerminalsAsync(CancellationToken ct = default)
    {
        var json = await SendAsync(HttpMethod.Get, $"{Api}/terminals/v1/list?limit=50", null, ct);
        var list = (json["data"]?["terminals"] ?? json["terminals"]) as JsonArray ?? [];
        return list.Where(t => t?["id"] is not null)
            .Select(t => new Terminal(t!["id"]!.ToString(), t["operating_mode"]?.ToString()))
            .ToList();
    }

    /// <summary>Coloca a maquininha no modo PDV (recebe cobranças do computador). Reinicie a maquininha depois.</summary>
    public Task SetPdvModeAsync(string terminal, CancellationToken ct = default) =>
        SendAsync(new HttpMethod("PATCH"), $"{Api}/terminals/v1/setup", new JsonObject
        {
            ["terminals"] = new JsonArray(new JsonObject { ["id"] = terminal, ["operating_mode"] = "PDV" })
        }, ct);

    public async Task<string> SendToTerminalAsync(decimal amount, string reference, CardKind kind, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(terminalId))
            throw new PaymentException("Escolha a maquininha em Configurações (engrenagem) > Maquininha e Pix.");
        var body = new JsonObject
        {
            ["type"] = "point",
            ["external_reference"] = reference,
            ["expiration_time"] = "PT15M",
            ["transactions"] = new JsonObject
            {
                ["payments"] = new JsonArray(new JsonObject { ["amount"] = Money(amount) })
            },
            ["config"] = new JsonObject
            {
                ["point"] = new JsonObject { ["terminal_id"] = terminalId, ["print_on_terminal"] = "no_ticket" },
                ["payment_method"] = new JsonObject { ["default_type"] = kind == CardKind.Debito ? "debit_card" : "credit_card" }
            }
        };
        var json = await SendAsync(HttpMethod.Post, $"{Api}/v1/orders", body, ct, idempotent: true);
        return json["id"]?.ToString() ?? throw new PaymentException("O Mercado Pago não confirmou o envio para a maquininha.");
    }

    public async Task<PaymentStatus> GetCardStatusAsync(string id, CancellationToken ct = default)
    {
        var json = await SendAsync(HttpMethod.Get, $"{Api}/v1/orders/{Uri.EscapeDataString(id)}", null, ct);
        var detail = json["status_detail"]?.ToString();
        return json["status"]?.ToString() switch
        {
            "processed" => new(PaymentState.Aprovado),
            "at_terminal" => new(PaymentState.NaMaquininha),
            "failed" => new(PaymentState.Recusado, detail),
            "canceled" or "cancelled" or "refunded" => new(PaymentState.Cancelado),
            "expired" => new(PaymentState.Expirado),
            _ => new(PaymentState.Aguardando, detail)
        };
    }

    public async Task CancelCardAsync(string id, CancellationToken ct = default)
    {
        try
        {
            await SendAsync(HttpMethod.Post, $"{Api}/v1/orders/{Uri.EscapeDataString(id)}/cancel", null, ct, idempotent: true);
        }
        catch (PaymentException)
        {
            // Já está na tela da maquininha: só dá para cancelar por lá.
            throw new PaymentException("A cobrança já está na maquininha. Cancele pelo botão vermelho da própria maquininha.");
        }
    }
}

/// <summary>PagBank: Pix com QR Code pela API de pedidos. (A cobrança de cartão no PC não é liberada para integrações novas.)</summary>
public sealed class PagBankClient(HttpClient http, string token, bool sandbox, string storeName, string email, string taxId)
    : PaymentApi(http, token), IPixProvider
{
    private string Api => sandbox ? "https://sandbox.api.pagseguro.com" : "https://api.pagseguro.com";

    public string Name => "PagBank";
    protected override string Company => "PagBank";

    public async Task<PixCharge> CreatePixAsync(decimal amount, string description, string reference, CancellationToken ct = default)
    {
        var doc = new string(taxId.Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(email) || doc.Length is not (11 or 14))
            throw new PaymentException("Coloque o e-mail e o CPF ou CNPJ em Configurações (engrenagem) > Maquininha e Pix. O PagBank pede os dois para gerar o Pix.");
        var cents = (int)Math.Round(amount * 100);
        var expires = DateTimeOffset.Now.AddMinutes(15);
        var body = new JsonObject
        {
            ["reference_id"] = reference,
            ["customer"] = new JsonObject
            {
                ["name"] = string.IsNullOrWhiteSpace(storeName) ? "Cliente" : storeName,
                ["email"] = email.Trim(),
                ["tax_id"] = doc
            },
            ["items"] = new JsonArray(new JsonObject
            {
                ["reference_id"] = reference,
                ["name"] = description,
                ["quantity"] = 1,
                ["unit_amount"] = cents
            }),
            ["qr_codes"] = new JsonArray(new JsonObject
            {
                ["amount"] = new JsonObject { ["value"] = cents },
                ["expiration_date"] = expires.ToString("yyyy-MM-dd'T'HH:mm:sszzz", Inv)
            })
        };
        var json = await SendAsync(HttpMethod.Post, $"{Api}/orders", body, ct, idempotent: false);
        var code = json["qr_codes"]?[0]?["text"]?.ToString();
        if (string.IsNullOrEmpty(code)) throw new PaymentException("O PagBank não devolveu o QR Code do Pix. Confira se a conta tem chave Pix cadastrada.");
        return new PixCharge(json["id"]!.ToString(), code, Qr.Png(code), expires.LocalDateTime);
    }

    public async Task<PaymentStatus> GetPixStatusAsync(string id, CancellationToken ct = default)
    {
        var json = await SendAsync(HttpMethod.Get, $"{Api}/orders/{Uri.EscapeDataString(id)}", null, ct);
        var statuses = (json["charges"] as JsonArray ?? []).Select(c => c?["status"]?.ToString()).ToList();
        if (statuses.Contains("PAID")) return new(PaymentState.Aprovado);
        if (statuses.Contains("DECLINED")) return new(PaymentState.Recusado);
        if (statuses.Contains("CANCELED")) return new(PaymentState.Cancelado);
        var exp = json["qr_codes"]?[0]?["expiration_date"]?.ToString();
        if (exp is not null && DateTimeOffset.TryParse(exp, Inv, DateTimeStyles.None, out var when) && when < DateTimeOffset.Now)
            return new(PaymentState.Expirado);
        return new(PaymentState.Aguardando);
    }

    /// <summary>O QR Code do PagBank só vence sozinho; não há o que cancelar do lado deles.</summary>
    public Task CancelPixAsync(string id, CancellationToken ct = default) => Task.CompletedTask;
}
