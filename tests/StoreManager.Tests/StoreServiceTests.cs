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
        Assert.Throws<StoreException>(() => _store.SaveSale(null, OrderType.Balcao, null, [], 0, null));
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
}
