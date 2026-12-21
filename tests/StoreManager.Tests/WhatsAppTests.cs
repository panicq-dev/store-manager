using System.Text.Json;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Core.Services.WhatsApp;
using Xunit;

namespace StoreManager.Tests;

public sealed class WhatsAppTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sm-wa-" + Guid.NewGuid().ToString("N"));
    private readonly StoreService _store;

    public WhatsAppTests()
    {
        _store = new StoreService(Path.Combine(_folder, "loja.db"), Path.Combine(_folder, "fotos"));
        _store.Initialize();
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Menu_has_active_products_and_options()
    {
        var cat = _store.SaveCategory(null, "Açaí");
        _store.SaveProduct(null, "Açaí no copo", null, 12, cat.Id, false, true, null,
            optionsJson: ProductOptions.Serialize(ProductOptions.AcaiTemplate()));
        _store.SaveProduct(null, "Escondido", null, 5, cat.Id, false, false, null);
        var json = JsonSerializer.Serialize(WhatsAppMenu.Build(_store, true, true, 5));
        var first = JsonDocument.Parse(json).RootElement.GetProperty("cardapio").GetProperty("categorias")[0];
        Assert.Equal("Açaí no copo", first.GetProperty("produtos")[0].GetProperty("nome").GetString());
        Assert.Equal(1, first.GetProperty("produtos").GetArrayLength());
        Assert.DoesNotContain("Escondido", json);
        Assert.Contains("\"gratis\"", json);
        Assert.Equal(WhatsAppMenu.Fingerprint(WhatsAppMenu.Build(_store, true, true, 5)), WhatsAppMenu.Fingerprint(WhatsAppMenu.Build(_store, true, true, 5)));
        Assert.NotEqual(WhatsAppMenu.Fingerprint(WhatsAppMenu.Build(_store, true, true, 5)), WhatsAppMenu.Fingerprint(WhatsAppMenu.Build(_store, false, true, 5)));
    }

    [Fact]
    public void Accepting_creates_open_order_and_reuses_customer_by_phone()
    {
        var p = _store.SaveProduct(null, "Pastel", null, 8, null, false, true, null);
        _store.SaveCustomer(null, "Maria", "(11) 99999-1234", null, null);
        var order = new WaOrder(7, 3, "5511999991234", "Maria S", "entrega", "Rua A, 10", "dinheiro", "R$ 50,00",
            [new WaItem(p.Id, "Pastel", "Carne", 10, 2)], 5, 25, "novo");
        var sale = WhatsAppMenu.Accept(_store, order, "caixa");
        Assert.Equal(SaleStatus.Aberta, sale.Status);
        Assert.Equal(OrderType.Delivery, sale.Type);
        Assert.Equal(25, sale.Total);
        Assert.Single(_store.GetCustomers());
        Assert.Equal("Rua A, 10", _store.GetCustomers()[0].Customer.Address);
        Assert.Contains("WhatsApp #3", sale.CustomerName);
        Assert.Contains("troco para R$ 50,00", sale.CustomerName);
    }

    [Fact]
    public void Poll_reads_numbers_sent_as_text()
    {
        const string body = """{"loja":{"nome":"X","numero":"+55 11","aberto":true},"pedidos":[{"id":"12","numero":1,"cliente":"5511","nome":null,"tipo":"retirada","endereco":null,"pagamento":"pix","troco":null,"itens":[{"pid":3,"nome":"A","opcoes":null,"preco":7.5,"qtd":1}],"taxa":"0.00","total":"7.50","status":"novo","criado":"2026-12-21T16:00:00Z"}]}""";
        var poll = JsonSerializer.Deserialize<WaPoll>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)
            { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString })!;
        Assert.Equal(12, poll.Pedidos[0].Id);
        Assert.Equal(7.5m, poll.Pedidos[0].Total);
        Assert.Equal("Pix", poll.Pedidos[0].PaymentLabel);
    }
}
