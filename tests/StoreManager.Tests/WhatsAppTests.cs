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
    public void Saving_a_product_raises_changed()
    {
        var times = 0;
        _store.Changed += () => times++;
        _store.SaveProduct(null, "Coxinha", null, 7, null, false, true, null);
        Assert.Equal(1, times);
        _store.GetProducts();
        Assert.Equal(1, times);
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
        // Aceitar de novo (o Vendaí fechou no meio) não cria outra venda.
        Assert.Equal("1", _store.GetSetting(WhatsAppMenu.AckKey(7)));
        Assert.Throws<StoreException>(() => WhatsAppMenu.Accept(_store, order, "caixa"));
        Assert.Single(_store.GetOpenSales());
    }

    [Fact]
    public void Order_shows_the_name_of_who_ordered()
    {
        var saved = _store.SaveCustomer(null, "Ana Souza", "(11) 99999-1234", null, null);
        WaOrder Order(long id, string phone, string? name) => new(id, (int)id, phone, name, "retirada", null, "pix", null, [new WaItem(null, "Pastel", null, 10, 1)], 0, 10, "novo");
        var sale = WhatsAppMenu.Accept(_store, Order(1, "5511999991234", "Gabriel"), "caixa");
        Assert.StartsWith("Gabriel · ", sale.CustomerName);
        Assert.Equal(saved.Id, sale.CustomerId);
        Assert.Equal("Ana Souza", _store.GetCustomers().Single().Customer.Name); // o cadastro é da loja, não muda sozinho
        Assert.StartsWith("Ana Souza · ", WhatsAppMenu.Accept(_store, Order(2, "551199991234", null), "caixa").CustomerName); // sem nome no WhatsApp
        Assert.NotEqual(saved.Id, WhatsAppMenu.Accept(_store, Order(3, "5521999991234", "Bia"), "caixa").CustomerId); // mesmo final, outro DDD
    }

    /// <summary>Com o robô montado (npm run build em whatsapp/), abre ele de verdade e conversa, sem ligar ao WhatsApp.</summary>
    [Fact]
    public async Task Talks_to_the_bot_process()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "StoreManager.slnx"))) root = Path.GetDirectoryName(root)!;
        var bot = Path.Combine(root, "whatsapp", "dist");
        Assert.SkipUnless(File.Exists(Path.Combine(bot, "node.exe")), "O robô não está montado.");
        using var client = new WhatsAppClient(bot, Path.Combine(_folder, "whatsapp ação"), () => Convert.ToBase64String(new byte[32]));
        Assert.False((await client.PollAsync()).Cardapio);
        await client.PublishMenuAsync(WhatsAppMenu.Build(_store, true, true, 5));
        var poll = await client.PollAsync();
        Assert.Equal("parado", poll.Situacao);
        Assert.True(poll.Cardapio);
        Assert.Empty(await client.ChatsAsync());
        var ex = await Assert.ThrowsAsync<WhatsAppException>(() => client.SetStatusAsync(99, "aceito"));
        Assert.Equal("Pedido não encontrado.", ex.Message);
        Assert.False(ex.Network);
        client.Dispose();
        await Task.Delay(1500); // o robô solta o banco ao fechar
    }
}
