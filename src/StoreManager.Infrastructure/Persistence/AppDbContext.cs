using Microsoft.EntityFrameworkCore;
using StoreManager.Domain.Entities;

namespace StoreManager.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<StoreSettings> StoreSettings => Set<StoreSettings>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductSize> ProductSizes => Set<ProductSize>();
    public DbSet<RecipeItem> RecipeItems => Set<RecipeItem>();
    public DbSet<AddonGroup> AddonGroups => Set<AddonGroup>();
    public DbSet<Addon> Addons => Set<Addon>();
    public DbSet<ProductAddonGroup> ProductAddonGroups => Set<ProductAddonGroup>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderItemAddon> OrderItemAddons => Set<OrderItemAddon>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<FinancialEntry> FinancialEntries => Set<FinancialEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
        configurationBuilder.Properties<string>().HaveMaxLength(500);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Username).HasMaxLength(60);
        });

        b.Entity<StoreSettings>(e => e.Property(x => x.ReceiptFooter).HasMaxLength(1000));

        b.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Color).HasMaxLength(9);
        });

        b.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.HasIndex(x => x.Code);
            e.HasIndex(x => x.Barcode);
            e.HasOne(x => x.Category).WithMany(c => c.Products).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Sizes).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Recipe).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.AddonGroups).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RecipeItem>(e =>
        {
            e.HasOne(x => x.StockItem).WithMany().HasForeignKey(x => x.StockItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ProductSize>().WithMany().HasForeignKey(x => x.ProductSizeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AddonGroup>(e =>
            e.HasMany(x => x.Addons).WithOne().HasForeignKey(x => x.AddonGroupId).OnDelete(DeleteBehavior.Cascade));

        b.Entity<Addon>(e =>
            e.HasOne<StockItem>().WithMany().HasForeignKey(x => x.StockItemId).OnDelete(DeleteBehavior.SetNull));

        b.Entity<ProductAddonGroup>(e =>
        {
            e.HasKey(x => new { x.ProductId, x.AddonGroupId });
            e.HasOne(x => x.AddonGroup).WithMany().HasForeignKey(x => x.AddonGroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<StockItem>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.DefaultSupplierId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<StockMovement>(e =>
        {
            e.HasOne(x => x.StockItem).WithMany().HasForeignKey(x => x.StockItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.StockItemId, x.CreatedAt });
            e.HasIndex(x => x.OrderId);
        });

        b.Entity<Purchase>(e =>
        {
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Date);
        });

        b.Entity<PurchaseItem>(e =>
            e.HasOne(x => x.StockItem).WithMany().HasForeignKey(x => x.StockItemId).OnDelete(DeleteBehavior.Restrict));

        b.Entity<Customer>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.HasIndex(x => x.Phone);
        });

        b.Entity<Order>(e =>
        {
            e.HasIndex(x => new { x.BusinessDate, x.Number }).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CashSessionId);
            e.Property(x => x.Subtotal);
            e.Property(x => x.Total);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OrderItem>(e =>
        {
            e.Property(x => x.Total);
            e.HasIndex(x => x.ProductId);
            e.HasMany(x => x.Addons).WithOne().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Payment>(e => e.HasIndex(x => x.CashSessionId));

        b.Entity<CashSession>(e =>
        {
            e.HasMany(x => x.Movements).WithOne().HasForeignKey(x => x.CashSessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Status);
            e.Property(x => x.Notes).HasMaxLength(1000);
        });

        b.Entity<FinancialEntry>(e =>
        {
            e.HasIndex(x => new { x.Type, x.DueDate });
            e.HasIndex(x => x.PaidDate);
            e.Property(x => x.Notes).HasMaxLength(1000);
        });
    }
}
