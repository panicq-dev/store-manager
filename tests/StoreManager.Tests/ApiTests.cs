using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StoreManager.Contracts;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Tests;

/// <summary>Sobe a API contra um PostgreSQL real. Defina STOREMANAGER_TEST_DB com a conexão
/// (ex.: Host=localhost;Username=postgres;Password=postgres). Sem ela, os testes de API são pulados.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public static readonly string? BaseConnection = Environment.GetEnvironmentVariable("STOREMANAGER_TEST_DB");
    private WebApplicationFactory<Program>? _factory;
    private string? _connection;

    public HttpClient? Client { get; private set; }

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(BaseConnection)) return;
        _connection = new NpgsqlConnectionStringBuilder(BaseConnection) { Database = $"storemanager_test_{Guid.NewGuid():N}" }.ToString();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", _connection);
            b.UseSetting("Jwt:Key", "chave-de-teste-com-mais-de-32-caracteres-123456");
        });
        Client = _factory.CreateClient();
        await Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is null) return;
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        await _factory.DisposeAsync();
    }
}

public class ApiTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private HttpClient Client
    {
        get
        {
            if (fixture.Client is null) Assert.Skip("Defina STOREMANAGER_TEST_DB para rodar os testes de API.");
            return fixture.Client!;
        }
    }

    private async Task<T> Send<T>(HttpMethod method, string url, object? body = null, string? token = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = JsonContent.Create(body, body.GetType(), options: Json);
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await Client.SendAsync(req, TestContext.Current.CancellationToken);
        var text = await res.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(res.StatusCode == expected || (expected == HttpStatusCode.OK && res.StatusCode == HttpStatusCode.Created),
            $"{method} {url} => {(int)res.StatusCode}: {text}");
        return string.IsNullOrEmpty(text) ? default! : System.Text.Json.JsonSerializer.Deserialize<T>(text, Json)!;
    }

    private static readonly SemaphoreSlim SetupLock = new(1, 1);
    private static string? _adminToken;

    private async Task<string> AdminAsync()
    {
        await SetupLock.WaitAsync();
        try
        {
            if (_adminToken is not null) return _adminToken;
            var status = await Send<AuthStatusResponse>(HttpMethod.Get, "/api/auth/status");
            var login = status.NeedsSetup
                ? await Send<LoginResponse>(HttpMethod.Post, "/api/auth/setup", new SetupRequest("Loja Teste", "Dono", "admin", "segredo123"))
                : await Send<LoginResponse>(HttpMethod.Post, "/api/auth/login", new LoginRequest("admin", "segredo123"));
            return _adminToken = login.Token;
        }
        finally
        {
            SetupLock.Release();
        }
    }

    [Fact]
    public async Task Rotas_protegidas_exigem_login()
    {
        using var res = await Client.GetAsync("/api/orders?open=true", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Senha_errada_retorna_401()
    {
        await AdminAsync();
        await Send<object>(HttpMethod.Post, "/api/auth/login", new LoginRequest("admin", "errada"), expected: HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Atendente_nao_recebe_pagamento_nem_ve_financeiro()
    {
        var admin = await AdminAsync();
        await Send<UserDto>(HttpMethod.Post, "/api/users", new UserUpsertRequest("Ana", "ana", UserRole.Atendente, true, "senha123"), admin);
        var ana = await Send<LoginResponse>(HttpMethod.Post, "/api/auth/login", new LoginRequest("ana", "senha123"));
        await Send<object>(HttpMethod.Get, "/api/financial", token: ana.Token, expected: HttpStatusCode.Forbidden);
        await Send<object>(HttpMethod.Post, $"/api/orders/{Guid.NewGuid()}/payments", new PaymentRequest(PaymentMethod.Pix, 1), ana.Token, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Venda_completa_baixa_estoque_e_aparece_no_relatorio()
    {
        var t = await AdminAsync();
        var polpa = await Send<StockItemDto>(HttpMethod.Post, "/api/stock/items",
            new StockItemUpsertRequest("Polpa teste", MeasureUnit.Mililitro, 1000, 0.02m, null, true, 5000), t);
        var copo = await Send<StockItemDto>(HttpMethod.Post, "/api/stock/items",
            new StockItemUpsertRequest("Copo teste 500", MeasureUnit.Unidade, 10, 0.3m, null, true, 50), t);
        var cat = await Send<CategoryDto>(HttpMethod.Post, "/api/categories", new CategoryUpsertRequest("Açaí teste", 0, null), t);
        var group = await Send<AddonGroupDto>(HttpMethod.Post, "/api/addon-groups", new AddonGroupUpsertRequest("Extras teste", 0, 3, 1, true,
            [new AddonInput(null, "Granola", 2), new AddonInput(null, "Nutella", 5)]), t);
        var product = await Send<ProductDto>(HttpMethod.Post, "/api/products", new ProductUpsertRequest(
            "Açaí teste", null, null, null, cat.Id, 0, false, PrintSector.Cozinha, true, false, 0,
            [new ProductSizeInput(null, "300 ml", 12, 1), new ProductSizeInput(null, "500 ml", 18, 1.5m)],
            [new RecipeItemInput(polpa.Id, 300), new RecipeItemInput(copo.Id, 1, "500 ml")],
            [group.Id]), t);
        var size500 = product.Sizes.Single(s => s.Name == "500 ml");

        await EnsureCashOpenAsync(t);
        var order = await Send<OrderDto>(HttpMethod.Post, "/api/orders", new OrderCreateRequest(OrderType.Balcao, "Maria", null, null, null, null, null, null,
            [new OrderItemInput(product.Id, 2, size500.Id, "sem açúcar", [new OrderItemAddonInput(group.Addons[0].Id), new OrderItemAddonInput(group.Addons[1].Id)])]), t);

        // Nutella grátis (mais cara), granola cobrada: 2 x (18 + 2) = 40
        Assert.Equal(40m, order.Total);

        order = await Send<OrderDto>(HttpMethod.Post, $"/api/orders/{order.Id}/payments", new PaymentRequest(PaymentMethod.Dinheiro, 50), t);
        Assert.Equal(10m, order.ChangeAmount);
        order = await Send<OrderDto>(HttpMethod.Post, $"/api/orders/{order.Id}/close", token: t);
        Assert.Equal(OrderStatus.Finalizado, order.Status);

        var items = await Send<List<StockItemDto>>(HttpMethod.Get, "/api/stock/items", token: t);
        Assert.Equal(5000 - 2 * 300 * 1.5m, items.Single(i => i.Id == polpa.Id).CurrentQuantity);
        Assert.Equal(48, items.Single(i => i.Id == copo.Id).CurrentQuantity);

        var summary = await Send<PeriodSummaryDto>(HttpMethod.Get, $"/api/reports/summary?from={order.BusinessDate:yyyy-MM-dd}&to={order.BusinessDate:yyyy-MM-dd}", token: t);
        Assert.True(summary.NetSales >= 40m);
        Assert.Contains(summary.TopProducts, p => p.Name == "Açaí teste 500 ml");

        // Cancelar depois de finalizado devolve o estoque
        await Send<OrderDto>(HttpMethod.Post, $"/api/orders/{order.Id}/cancel", new CancelRequest("teste"), t);
        items = await Send<List<StockItemDto>>(HttpMethod.Get, "/api/stock/items", token: t);
        Assert.Equal(5000, items.Single(i => i.Id == polpa.Id).CurrentQuantity);
    }

    private static readonly SemaphoreSlim CashLock = new(1, 1);

    private async Task EnsureCashOpenAsync(string token)
    {
        await CashLock.WaitAsync();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/cash/current");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await Client.SendAsync(req, TestContext.Current.CancellationToken);
            if (res.StatusCode == HttpStatusCode.NoContent)
                await Send<CashSessionDto>(HttpMethod.Post, "/api/cash/open", new CashOpenRequest(100), token);
        }
        finally
        {
            CashLock.Release();
        }
    }

    [Fact]
    public async Task Venda_offline_sincroniza_uma_vez_so()
    {
        var t = await AdminAsync();
        var cat = await Send<CategoryDto>(HttpMethod.Post, "/api/categories", new CategoryUpsertRequest("Bebidas teste", 1, null), t);
        var refri = await Send<ProductDto>(HttpMethod.Post, "/api/products", new ProductUpsertRequest(
            "Refri teste", null, null, null, cat.Id, 6, false, PrintSector.Nenhum, true, false, 0, null, null, null), t);

        var sale = new OfflineSaleRequest(Guid.CreateVersion7(), DateTimeOffset.Now, OrderType.Balcao, null, null, null, null, 0, 0,
            [new OrderItemInput(refri.Id, 2)], [new PaymentRequest(PaymentMethod.Pix, 12)]);
        var first = await Send<OrderDto>(HttpMethod.Post, "/api/orders/sync", sale, t);
        var second = await Send<OrderDto>(HttpMethod.Post, "/api/orders/sync", sale, t);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.Number, second.Number);
        Assert.True(first.CreatedOffline);
        Assert.Equal(OrderStatus.Finalizado, first.Status);
    }

    [Fact]
    public async Task Compra_atualiza_custo_medio_e_gera_conta_a_pagar()
    {
        var t = await AdminAsync();
        var item = await Send<StockItemDto>(HttpMethod.Post, "/api/stock/items",
            new StockItemUpsertRequest("Leite em pó teste", MeasureUnit.Grama, 0, 0.04m, null, true, 1000), t);
        var today = DateOnly.FromDateTime(DateTime.Today);
        await Send<PurchaseDto>(HttpMethod.Post, "/api/purchases", new PurchaseCreateRequest(null, "123", today, null,
            [new PurchaseItemInput(item.Id, 1000, 0.06m)], true, today.AddDays(10)), t);

        var items = await Send<List<StockItemDto>>(HttpMethod.Get, "/api/stock/items", token: t);
        var updated = items.Single(i => i.Id == item.Id);
        Assert.Equal(2000, updated.CurrentQuantity);
        Assert.Equal(0.05m, updated.AverageCost);

        var bills = await Send<List<FinancialEntryDto>>(HttpMethod.Get,
            $"/api/financial?from={today.AddDays(10):yyyy-MM-dd}&to={today.AddDays(10):yyyy-MM-dd}&type=Despesa", token: t);
        Assert.Contains(bills, b => b.Amount == 60m && b.Category == "Fornecedores");
    }
}
