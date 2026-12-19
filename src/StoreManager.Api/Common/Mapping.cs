using StoreManager.Contracts;
using StoreManager.Domain.Entities;

namespace StoreManager.Api.Common;

public static class Mapping
{
    public static UserDto ToDto(this User u) => new(u.Id, u.Name, u.Username, u.Role, u.Active, u.LastLoginAt);

    public static StoreSettingsDto ToDto(this StoreSettings s) => new(
        s.StoreName, s.LegalName, s.Document, s.Phone, s.Address, s.City, s.ReceiptFooter,
        s.PixKey, s.PixMerchantName, s.PixMerchantCity, s.ServiceFeePercent, s.DefaultDeliveryFee, s.LoyaltyPointsPerReal);

    public static CategoryDto ToDto(this Category c) => new(c.Id, c.Name, c.SortOrder, c.Color, c.Active);

    public static ProductDto ToDto(this Product p)
    {
        decimal Cost(IEnumerable<RecipeItem> items) => items.Sum(r => r.Quantity * (r.StockItem?.AverageCost ?? 0));
        var general = Cost(p.Recipe.Where(r => r.ProductSizeId == null));
        return new ProductDto(
        p.Id, p.Name, p.Description, p.Code, p.Barcode, p.CategoryId, p.Category?.Name, p.Price,
        p.SoldByWeight, p.PrintSector, p.Active, p.Featured, p.SortOrder,
        Math.Round(general, 2),
        p.Sizes.OrderBy(s => s.SortOrder).ThenBy(s => s.Price)
            .Select(s => new ProductSizeDto(s.Id, s.Name, s.Price, s.RecipeFactor, s.SortOrder,
                Math.Round(general * s.RecipeFactor + Cost(p.Recipe.Where(r => r.ProductSizeId == s.Id)), 2))).ToList(),
        p.Recipe.Select(r => new RecipeItemDto(r.StockItemId, r.StockItem?.Name, r.StockItem?.Unit, r.Quantity, r.StockItem?.AverageCost,
            r.ProductSizeId, p.Sizes.FirstOrDefault(s => s.Id == r.ProductSizeId)?.Name)).ToList(),
        p.AddonGroups.OrderBy(g => g.SortOrder).Select(g => g.AddonGroupId).ToList());
    }

    public static AddonGroupDto ToDto(this AddonGroup g) => new(
        g.Id, g.Name, g.MinSelect, g.MaxSelect, g.FreeQuantity, g.Active,
        g.Addons.OrderBy(a => a.SortOrder).ThenBy(a => a.Name)
            .Select(a => new AddonDto(a.Id, a.Name, a.Price, a.Active, a.SortOrder, a.StockItemId, a.StockQuantity)).ToList());

    public static StockItemDto ToDto(this StockItem s) => new(
        s.Id, s.Name, s.Unit, s.CurrentQuantity, s.MinimumQuantity, s.AverageCost,
        Math.Round(Math.Max(s.CurrentQuantity, 0) * s.AverageCost, 2), s.IsBelowMinimum, s.DefaultSupplierId, s.Active);

    public static StockMovementDto ToDto(this StockMovement m) => new(
        m.Id, m.StockItemId, m.StockItem?.Name ?? string.Empty, m.Type, m.Quantity, m.UnitCost, m.BalanceAfter,
        m.Reason, m.OrderId, m.CreatedAt);

    public static SupplierDto ToDto(this Supplier s) => new(s.Id, s.Name, s.Document, s.Phone, s.Email, s.Notes, s.Active);

    public static PurchaseDto ToDto(this Purchase p) => new(
        p.Id, p.SupplierId, p.Supplier?.Name, p.InvoiceNumber, p.Date, p.Total, p.Notes,
        p.Items.Select(i => new PurchaseItemDto(i.StockItemId, i.StockItem?.Name ?? string.Empty, i.Quantity, i.UnitCost, i.Total)).ToList());

    public static CustomerDto ToDto(this Customer c) => new(
        c.Id, c.Name, c.Phone, c.Document, c.Address, c.Neighborhood, c.AddressReference, c.Notes, c.BirthDate,
        c.LoyaltyPoints, c.Balance, c.Active);

    public static OrderItemDto ToDto(this OrderItem i) => new(
        i.Id, i.ProductId, i.ProductSizeId, i.ProductName, i.Quantity, i.UnitPrice, i.Total, i.Notes, i.Status, i.PrintSector,
        i.Addons.Select(a => new OrderItemAddonDto(a.AddonId, a.Name, a.UnitPrice, a.Quantity)).ToList());

    public static OrderDto ToDto(this Order o) => new(
        o.Id, o.Number, o.BusinessDate, o.Type, o.Status, o.Identifier, o.CustomerId, o.CustomerName ?? o.Customer?.Name,
        o.CustomerPhone, o.DeliveryAddress, o.Notes, o.Subtotal, o.Discount, o.ServiceFee, o.DeliveryFee, o.Total,
        o.PaidAmount, o.RemainingAmount, o.ChangeAmount, o.CreatedAt, o.ClosedAt, o.CancelReason, o.CreatedOffline,
        o.Items.OrderBy(i => i.CreatedAt).Select(i => i.ToDto()).ToList(),
        o.Payments.OrderBy(p => p.CreatedAt).Select(p => new PaymentDto(p.Id, p.Method, p.Amount, p.Tendered, p.Change, p.CreatedAt)).ToList());

    public static FinancialEntryDto ToDto(this FinancialEntry f, DateOnly today) => new(
        f.Id, f.Type, f.Description, f.Category, f.Amount, f.DueDate, f.PaidDate, f.Status, f.PaymentMethod,
        f.SupplierId, f.Notes, f.IsOverdue(today));
}
