using System.Net;
using System.Text;
using StoreManager.Core.Services.Payments;
using Xunit;

namespace StoreManager.Tests;

public sealed class PaymentTests
{
    /// <summary>Responde sempre o mesmo JSON e guarda o último pedido.</summary>
    private sealed class FakeHandler(HttpStatusCode code, string json) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task MercadoPago_pix_returns_qr()
    {
        var png = Convert.ToBase64String(Qr.Png("abc"));
        var fake = new FakeHandler(HttpStatusCode.Created,
            """{"id":123,"status":"pending","point_of_interaction":{"transaction_data":{"qr_code":"000201PIX","qr_code_base64":"PNG"}}}""".Replace("PNG", png));
        var mp = new MercadoPagoClient(new HttpClient(fake), "TEST-1", "loja@exemplo.com", null);
        var pix = await mp.CreatePixAsync(12.5m, "Venda #001", "venda-1");
        Assert.Equal("123", pix.Id);
        Assert.Equal("000201PIX", pix.CopyPaste);
        Assert.NotEmpty(pix.QrPng);
        Assert.Contains("\"payment_method_id\":\"pix\"", fake.LastBody);
        Assert.Contains("\"transaction_amount\":12.5", fake.LastBody);
        Assert.Equal("Bearer", fake.Last!.Headers.Authorization!.Scheme);
        Assert.True(fake.Last.Headers.Contains("X-Idempotency-Key"));
    }

    [Theory]
    [InlineData("processed", PaymentState.Aprovado)]
    [InlineData("at_terminal", PaymentState.NaMaquininha)]
    [InlineData("created", PaymentState.Aguardando)]
    [InlineData("failed", PaymentState.Recusado)]
    [InlineData("canceled", PaymentState.Cancelado)]
    [InlineData("expired", PaymentState.Expirado)]
    public async Task MercadoPago_card_status(string status, PaymentState expected)
    {
        var mp = new MercadoPagoClient(new HttpClient(new FakeHandler(HttpStatusCode.OK, $$"""{"id":"ORD1","status":"{{status}}"}""")), "t", "", "TERM");
        Assert.Equal(expected, (await mp.GetCardStatusAsync("ORD1")).State);
    }

    [Fact]
    public async Task MercadoPago_card_sends_terminal_and_type()
    {
        var fake = new FakeHandler(HttpStatusCode.Created, """{"id":"ORD1","status":"created"}""");
        var mp = new MercadoPagoClient(new HttpClient(fake), "t", "", "NEWLAND_N950__N950NCB801293324");
        Assert.Equal("ORD1", await mp.SendToTerminalAsync(30m, "venda-2", CardKind.Debito));
        Assert.Contains("\"type\":\"point\"", fake.LastBody);
        Assert.Contains("\"amount\":\"30.00\"", fake.LastBody);
        Assert.Contains("debit_card", fake.LastBody);
        Assert.Contains("NEWLAND_N950__N950NCB801293324", fake.LastBody);
    }

    [Fact]
    public async Task Missing_token_and_bad_token_give_clear_messages()
    {
        var mp = new MercadoPagoClient(new HttpClient(new FakeHandler(HttpStatusCode.OK, "{}")), "", "a@b.c", null);
        var ex = await Assert.ThrowsAsync<PaymentException>(() => mp.CreatePixAsync(1, "x", "y"));
        Assert.Contains("chave de acesso", ex.Message);

        var bad = new MercadoPagoClient(new HttpClient(new FakeHandler(HttpStatusCode.Unauthorized, """{"message":"invalid"}""")), "x", "a@b.c", null);
        ex = await Assert.ThrowsAsync<PaymentException>(() => bad.CreatePixAsync(1, "x", "y"));
        Assert.Contains("recusou", ex.Message);
    }

    [Fact]
    public async Task PagBank_pix_and_status()
    {
        var fake = new FakeHandler(HttpStatusCode.Created, """{"id":"ORDE_1","qr_codes":[{"id":"QRCO_1","text":"00020101PB"}]}""");
        var pb = new PagBankClient(new HttpClient(fake), "tok", sandbox: true, "Açaí da Vila", "loja@exemplo.com", "123.456.789-09");
        var pix = await pb.CreatePixAsync(10m, "Venda #002", "venda-2");
        Assert.Equal("ORDE_1", pix.Id);
        Assert.Equal("00020101PB", pix.CopyPaste);
        Assert.Equal("sandbox.api.pagseguro.com", fake.Last!.RequestUri!.Host);
        Assert.Contains("\"value\":1000", fake.LastBody);
        Assert.Contains("\"tax_id\":\"12345678909\"", fake.LastBody);

        var paid = new PagBankClient(new HttpClient(new FakeHandler(HttpStatusCode.OK, """{"id":"ORDE_1","charges":[{"status":"PAID"}]}""")), "tok", false, "", "a@b.c", "12345678909");
        Assert.Equal(PaymentState.Aprovado, (await paid.GetPixStatusAsync("ORDE_1")).State);
        var waiting = new PagBankClient(new HttpClient(new FakeHandler(HttpStatusCode.OK, """{"id":"ORDE_1"}""")), "tok", false, "", "a@b.c", "12345678909");
        Assert.Equal(PaymentState.Aguardando, (await waiting.GetPixStatusAsync("ORDE_1")).State);
    }

    [Fact]
    public async Task PagBank_requires_email_and_document()
    {
        var pb = new PagBankClient(new HttpClient(new FakeHandler(HttpStatusCode.OK, "{}")), "tok", false, "", "", "");
        await Assert.ThrowsAsync<PaymentException>(() => pb.CreatePixAsync(1, "x", "y"));
    }

    [Fact]
    public void Terminal_display_is_short()
    {
        Assert.Equal("N950 · final 293324", new Terminal("NEWLAND_N950__N950NCB801293324", "PDV").Display);
    }
}
