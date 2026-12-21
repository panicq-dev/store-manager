using StoreManager.Core.Data;
using StoreManager.Core.Services;
using Xunit;

namespace StoreManager.Tests;

public sealed class StoreServiceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sm-test-" + Guid.NewGuid().ToString("N"));
    private readonly StoreService _store;

    public StoreServiceTests()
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
    public void Login_works_only_with_right_password()
    {
        _store.SaveUser(null, "Maria", "Maria", "1234", isAdmin: true, active: true);
        Assert.NotNull(_store.Login("maria", "1234"));
        Assert.Null(_store.Login("maria", "errada"));
    }

    [Fact]
    public void Cannot_remove_last_admin()
    {
        var u = _store.SaveUser(null, "Maria", "maria", "1234", true, true);
        Assert.Throws<StoreException>(() => _store.SaveUser(u.Id, "Maria", "maria", null, isAdmin: false, active: true));
    }

    [Fact]
    public void Sale_numbers_totals_and_change()
    {
        var a = _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 13m, 2), (null, "Água", 3.5m, 1)], 1.5m, "maria",
            PaymentMethod.Dinheiro, 50m);
        Assert.Equal(1, a.Number);
        Assert.Equal(28m, a.Total);
        Assert.Equal(22m, a.Change);
        Assert.Equal(SaleStatus.Paga, a.Status);

        var b = _store.SaveSale(null, OrderType.Mesa, "Mesa 4", [(null, "Pastel", 9m, 1)], 0, "maria");
        Assert.Equal(2, b.Number);
        Assert.Single(_store.GetOpenSales());

        // Reabrir, mudar itens e pagar no cartão
        var paid = _store.SaveSale(b.Id, OrderType.Mesa, "Mesa 4", [(null, "Pastel", 9m, 2)], 0, "maria", PaymentMethod.Cartao);
        Assert.Equal(18m, paid.Total);
        Assert.Equal(0m, paid.Change);
        Assert.Empty(_store.GetOpenSales());
    }

    [Fact]
    public void Cash_payment_below_total_is_rejected()
    {
        Assert.Throws<StoreException>(() =>
            _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 13m, 1)], 0, null, PaymentMethod.Dinheiro, 10m));
    }

    [Fact]
    public void Empty_order_is_rejected()
    {
        Assert.Throws<StoreException>(() => _store.SaveSale(null, OrderType.Balcao, null, Array.Empty<SaleLine>(), 0, null));
    }

    [Fact]
    public void Summary_counts_paid_sales_and_expenses()
    {
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 13m, 2)], 0, null, PaymentMethod.Pix);
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Pastel", 9m, 1)], 0, null, PaymentMethod.Cartao);
        var cancelled = _store.SaveSale(null, OrderType.Balcao, null, [(null, "Pastel", 9m, 5)], 0, null, PaymentMethod.Cartao);
        _store.CancelSale(cancelled.Id);
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Pastel", 9m, 1)], 0, null); // aberta: não conta
        var today = DateOnly.FromDateTime(DateTime.Now);
        _store.AddExpense(today, "Gelo", "Compras", 10m);

        var s = _store.Summarize(today, today);
        Assert.Equal(35m, s.Revenue);
        Assert.Equal(2, s.SalesCount);
        Assert.Equal(17.5m, s.AverageTicket);
        Assert.Equal(25m, s.Profit);
        Assert.Equal("Açaí", s.TopProducts[0].Name);
        Assert.Equal(26m, s.ByMethod.Single(m => m.Method == PaymentMethod.Pix).Amount);
    }

    [Fact]
    public void Product_photo_is_copied_into_app_folder()
    {
        var img = Path.Combine(_folder, "foto.png");
        File.WriteAllBytes(img, [1, 2, 3]);
        var cat = _store.SaveCategory(null, "Açaí");
        var p = _store.SaveProduct(null, "Açaí no copo", "300 ml", 13m, cat.Id, true, true, img);
        var saved = _store.GetProducts().Single();
        Assert.Equal("Açaí", saved.Category!.Name);
        Assert.NotNull(_store.PhotoPath(saved));
        Assert.StartsWith(Path.Combine(_folder, "fotos"), _store.PhotoPath(saved));
        _store.SaveProduct(p.Id, "Açaí no copo", "300 ml", 13m, cat.Id, true, true, null, removePhoto: true);
        Assert.Null(_store.PhotoPath(_store.GetProducts().Single()));
    }

    [Fact]
    public void Demo_seed_creates_menu_once()
    {
        DemoData.Seed(_store);
        DemoData.Seed(_store);
        Assert.Equal(9, _store.GetProducts().Count);
        Assert.Equal(3, _store.GetCategories().Count);
    }

    [Fact]
    public void Previous_period_and_percent()
    {
        var (from, to) = StoreService.PreviousPeriod(new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 14));
        Assert.Equal(new DateOnly(2026, 12, 1), from);
        Assert.Equal(new DateOnly(2026, 12, 7), to);
        Assert.Equal(50m, StoreService.PercentChange(150, 100));
        Assert.Null(StoreService.PercentChange(10, 0));
    }

    [Fact]
    public void Customer_history_and_totals()
    {
        var ana = _store.SaveCustomer(null, " Ana ", "11 99999-0000", null, null);
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 10m, 2)], 0, "x", PaymentMethod.Pix, 0, customerId: ana.Id);
        _store.SaveSale(null, OrderType.Balcao, "Outro nome", [(null, "Pastel", 7m, 1)], 0, "x", PaymentMethod.Cartao, 0, customerId: ana.Id);
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Suco", 5m, 1)], 0, "x", PaymentMethod.Dinheiro, 5);

        var info = Assert.Single(_store.GetCustomers("ana"));
        Assert.Equal(2, info.Purchases);
        Assert.Equal(27m, info.Spent);
        Assert.Single(_store.GetCustomers("9999"));
        var history = _store.GetCustomerSales(ana.Id);
        Assert.Equal(2, history.Count);
        Assert.Contains(history, s => s.CustomerName == "Ana");

        _store.DeleteCustomer(ana.Id);
        Assert.Empty(_store.GetCustomers());
        Assert.Equal(3, _store.GetSales(DateOnly.FromDateTime(DateTime.Now), DateOnly.FromDateTime(DateTime.Now)).Count);
    }

    [Fact]
    public void Payment_reference_is_saved()
    {
        var sale = _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 10m, 1)], 0, "x", PaymentMethod.Pix, 0,
            paymentProvider: "Mercado Pago", paymentReference: "123");
        Assert.Equal("Mercado Pago", sale.PaymentProvider);
        Assert.Equal("123", sale.PaymentReference);
    }

    [Fact]
    public void Revenue_series_by_hour_and_by_day()
    {
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 10m, 1)], 0, "x", PaymentMethod.Pix, 0);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var hours = _store.RevenueSeries(today, today);
        Assert.Equal(24, hours.Count);
        Assert.Equal(10m, hours[DateTime.Now.Hour]);
        var days = _store.RevenueSeries(today.AddDays(-6), today);
        Assert.Equal(7, days.Count);
        Assert.Equal(10m, days[6]);
        var months = _store.LastMonths(6, today);
        Assert.Equal(6, months.Count);
        Assert.Equal(10m, months[^1].Revenue);
    }

    [Fact]
    public void Forgotten_password_can_be_reset_with_code_from_file()
    {
        _store.SaveUser(null, "Maria", "maria", "1234", true, true);
        var file = PasswordRecovery.Create(_store, _folder, "Maria");
        var code = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(file), @"\d{6}").Value;
        Assert.Throws<StoreException>(() => PasswordRecovery.Reset(_store, _folder, "maria", "000000", "nova1"));
        PasswordRecovery.Reset(_store, _folder, "maria", code, "nova1");
        Assert.NotNull(_store.Login("maria", "nova1"));
        Assert.False(File.Exists(file));
        Assert.Throws<StoreException>(() => PasswordRecovery.Reset(_store, _folder, "maria", code, "outra"));
    }

    [Fact]
    public void Recovery_code_dies_after_five_wrong_tries()
    {
        _store.SaveUser(null, "Maria", "maria", "1234", true, true);
        var file = PasswordRecovery.Create(_store, _folder, "maria");
        var code = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(file), @"\d{6}").Value;
        var wrong = code == "111111" ? "222222" : "111111";
        for (var i = 0; i < 5; i++)
            Assert.Throws<StoreException>(() => PasswordRecovery.Reset(_store, _folder, "maria", wrong, "nova1"));
        Assert.Throws<StoreException>(() => PasswordRecovery.Reset(_store, _folder, "maria", code, "nova1"));
        Assert.NotNull(_store.Login("maria", "1234"));
    }

    [Fact]
    public void Cash_open_movements_and_close()
    {
        Assert.Null(_store.GetOpenCash());
        _store.OpenCash(100m, "Ana");
        Assert.Throws<StoreException>(() => _store.OpenCash(50m, "Ana"));
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 20m, 1)], 0, "Ana", PaymentMethod.Dinheiro, 50);
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Pastel", 10m, 1)], 0, "Ana", PaymentMethod.Cartao, 0);
        _store.AddCashMovement(CashMovementKind.Suprimento, 30m, "", "Ana");
        _store.AddCashMovement(CashMovementKind.Sangria, 40m, "Depósito", "Ana");
        Assert.Throws<StoreException>(() => _store.AddCashMovement(CashMovementKind.Sangria, 1000m, "x", "Ana"));

        var report = _store.CashReport(_store.GetOpenCash()!);
        Assert.Equal(20m, report.CashSales);
        Assert.Equal(10m, report.CardSales);
        Assert.Equal(110m, report.ExpectedCash); // 100 + 20 + 30 - 40

        var closed = _store.CloseCash(105m, null, "Ana");
        Assert.Equal(-5m, closed.Difference);
        Assert.Equal(30m, closed.SalesTotal);
        Assert.Null(_store.GetOpenCash());
        Assert.Single(_store.GetClosedCash());
    }

    [Fact]
    public void Summary_can_filter_by_hours()
    {
        _store.SaveSale(null, OrderType.Balcao, null, [(null, "Açaí", 10m, 1)], 0, "x", PaymentMethod.Pix, 0);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var h = DateTime.Now.Hour;
        Assert.Equal(10m, _store.Summarize(today, today, h, h + 1).Revenue);
        Assert.Equal(0m, _store.Summarize(today, today, (h + 1) % 24, (h + 1) % 24 + 1).Revenue);
    }

    [Fact]
    public void Options_price_with_free_count_and_rules()
    {
        var groups = ProductOptions.AcaiTemplate();
        groups[1].FreeCount = 0; // complementos grátis já têm preço 0
        groups[2].FreeCount = 1; // 1 adicional grátis, o resto pago
        var chosen = new List<IReadOnlyList<int>> { new[] { 1 }, new[] { 0, 1 }, new[] { 0, 1 } };
        // 500 ml (+6) + grátis (0) + Nutella grátis (1º) + Kiwi (+3)
        Assert.Equal(9m, ProductOptions.Extra(groups, chosen));
        Assert.Null(ProductOptions.Problem(groups, chosen));
        Assert.NotNull(ProductOptions.Problem(groups, new List<IReadOnlyList<int>> { Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>() }));
        Assert.NotNull(ProductOptions.Problem(groups, new List<IReadOnlyList<int>> { new[] { 0 }, new[] { 0, 1, 2, 3 }, Array.Empty<int>() }));
        Assert.Equal("500 ml · Granola, Banana · Nutella, Kiwi", ProductOptions.Describe(groups, chosen));

        var json = ProductOptions.Serialize(groups);
        Assert.Equal(3, ProductOptions.Parse(json).Count);
        Assert.Null(ProductOptions.Serialize([new OptionGroup { Name = "Vazio" }]));
    }

    [Fact]
    public void Tabs_add_items_and_merge()
    {
        _store.AddToTab(12, [new SaleLine(null, "Açaí", 16m, 1, "500 ml · Granola", "sem banana")], OrderType.Mesa, null, "x");
        _store.AddToTab(12, [new SaleLine(null, "Açaí", 16m, 1, "500 ml · Granola", "sem banana"), new SaleLine(null, "Suco", 6m, 2)], OrderType.Mesa, null, "x");
        var tab = _store.FindOpenTab(12)!;
        Assert.Equal(2, tab.Items.Count);
        Assert.Equal(2, tab.Items.Single(i => i.ProductName == "Açaí").Quantity);
        Assert.Equal("sem banana", tab.Items.Single(i => i.ProductName == "Açaí").Notes);
        Assert.Equal(44m, tab.Total);
        Assert.Throws<StoreException>(() => _store.SaveSale(null, OrderType.Mesa, null, [new SaleLine(null, "x", 1m, 1)], 0, "x", tabNumber: 12));

        _store.SaveSale(tab.Id, tab.Type, null, tab.Items.Select(i => new SaleLine(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.Options, i.Notes)), 0, "x", PaymentMethod.Pix);
        Assert.Null(_store.FindOpenTab(12));
        _store.AddToTab(12, [new SaleLine(null, "Suco", 6m, 1)], OrderType.Mesa, null, "x"); // reabre o número
        Assert.NotNull(_store.FindOpenTab(12));
    }

    [Fact]
    public void Tab_keeps_discount()
    {
        var p = _store.SaveProduct(null, "Suco", null, 10m, null, false, true, null);
        var first = _store.AddToTab(30, [new SaleLine(p.Id, p.Name, 10m, 2)], OrderType.Mesa, null, null, discount: 2m);
        Assert.Equal(18m, first.Total);
        var second = _store.AddToTab(30, [new SaleLine(p.Id, p.Name, 10m, 1)], OrderType.Mesa, null, null, discount: 1m);
        Assert.Equal(27m, second.Total);
    }

    [Fact]
    public void Paid_order_stays_in_progress_until_done()
    {
        var p = _store.SaveProduct(null, "Pastel", null, 8, null, false, true, null);
        var open = _store.SaveSale(null, OrderType.Balcao, null, [new SaleLine(p.Id, "Pastel", 8, 1)], 0, "caixa");
        var paid = _store.SaveSale(null, OrderType.Balcao, null, [new SaleLine(p.Id, "Pastel", 8, 2)], 0, "caixa", PaymentMethod.Pix);
        Assert.Equal([paid.Id], _store.GetInProgress().Select(s => s.Id));
        Assert.Equal(0, _store.MarkKitchenPrinted(paid.Id));
        Assert.Equal(1, _store.MarkKitchenPrinted(paid.Id));
        _store.CompleteSale(paid.Id);
        Assert.Empty(_store.GetInProgress());
        _store.CompleteSale(paid.Id, done: false);
        Assert.Single(_store.GetInProgress());
        _store.CancelSale(paid.Id);
        Assert.Empty(_store.GetInProgress());
        Assert.NotEqual(open.Id, paid.Id);
    }

    [Fact]
    public void Kitchen_gets_only_what_was_added_to_the_tab()
    {
        SaleItem[] before = [new() { ProductName = "Pastel", Quantity = 2, Options = "Carne" }, new() { ProductName = "Suco", Quantity = 1 }];
        var added = Kitchen.NewItems(before,
            [new SaleLine(1, "Pastel", 8, 3, "Carne"), new SaleLine(2, "Suco", 5, 1), new SaleLine(1, "Pastel", 8, 1, "Queijo", "bem frito")]);
        Assert.Equal(2, added.Count);
        Assert.Equal((1, "Carne"), (added[0].Quantity, added[0].Options));
        Assert.Equal(("Queijo", "bem frito"), (added[1].Options, added[1].Notes));
        Assert.Empty(Kitchen.NewItems(before, [new SaleLine(1, "Pastel", 8, 1, "Carne")]));
    }

    [Fact]
    public void Pdf_has_valid_xref()
    {
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
        var pdf = SimplePdf.FromJpeg(jpeg, 10, 20, 226.77, 300);
        var text = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", text);
        var start = int.Parse(text[(text.LastIndexOf("startxref\n") + 10)..].Split('\n')[0]);
        Assert.StartsWith("xref", text[start..]);
        var entries = text[start..].Split('\n').Skip(3).Take(5).Select(l => int.Parse(l[..10])).ToList();
        for (var n = 0; n < 5; n++) Assert.StartsWith($"{n + 1} 0 obj", text[entries[n]..]);
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "vendai-teste.pdf"), pdf);
    }
}
