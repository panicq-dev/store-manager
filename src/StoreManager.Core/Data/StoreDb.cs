using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StoreManager.Core.Data;

/// <summary>Banco local (um arquivo SQLite neste computador).</summary>
public sealed class StoreDb(DbContextOptions<StoreDb> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Setting> Settings => Set<Setting>();

    public static StoreDb Open(string dbPath) =>
        new(new DbContextOptionsBuilder<StoreDb>().UseSqlite($"Data Source={dbPath}").Options);

    protected override void OnModelCreating(ModelBuilder b)
    {
        // SQLite não soma/ordena decimal: valores guardados como double (sobra precisão para valores de loja).
        b.Entity<Category>().Property(c => c.Name).HasMaxLength(80);
        b.Entity<Product>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(120);
            e.Property(p => p.Price).HasConversion<double>();
            e.Ignore(p => p.HasOptions);
            e.HasOne(p => p.Category).WithMany(c => c.Products).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Sale>(e =>
        {
            e.HasIndex(s => new { s.BusinessDate, s.Number }).IsUnique();
            e.HasIndex(s => s.Status);
            e.HasIndex(s => s.TabNumber);
            e.Property(s => s.Discount).HasConversion<double>();
            e.Property(s => s.Total).HasConversion<double>();
            e.Property(s => s.AmountReceived).HasConversion<double>();
            e.Property(s => s.Change).HasConversion<double>();
            e.Ignore(s => s.Subtotal);
            e.HasOne(s => s.Customer).WithMany().HasForeignKey(s => s.CustomerId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(s => s.CustomerId);
            e.HasMany(s => s.Items).WithOne().HasForeignKey(i => i.SaleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SaleItem>(e =>
        {
            e.Property(i => i.UnitPrice).HasConversion<double>();
            e.Ignore(i => i.Total);
        });
        b.Entity<CashSession>(e =>
        {
            e.Property(c => c.OpeningAmount).HasConversion<double>();
            e.Property(c => c.ExpectedCash).HasConversion<double>();
            e.Property(c => c.CountedCash).HasConversion<double>();
            e.Property(c => c.SalesTotal).HasConversion<double>();
            e.Ignore(c => c.IsOpen);
            e.Ignore(c => c.Difference);
            e.HasIndex(c => c.ClosedAt);
            e.HasMany(c => c.Movements).WithOne().HasForeignKey(m => m.CashSessionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CashMovement>().Property(m => m.Amount).HasConversion<double>();
        b.Entity<Customer>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(120);
            e.Property(c => c.Phone).HasMaxLength(40);
            e.HasIndex(c => c.Name);
        });
        b.Entity<Expense>().Property(x => x.Amount).HasConversion<double>();
        b.Entity<User>().HasIndex(u => u.Username).IsUnique();
        b.Entity<Setting>().HasKey(s => s.Key);
    }
}

/// <summary>Usado só pelo "dotnet ef" para gerar migrações.</summary>
public sealed class StoreDbDesignFactory : IDesignTimeDbContextFactory<StoreDb>
{
    public StoreDb CreateDbContext(string[] args) => StoreDb.Open("design.db");
}
