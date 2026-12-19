using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Api.Services;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class StockEndpoints
{
    public static void MapStockEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/stock").WithTags("Estoque").RequireAuthorization();

        g.MapGet("/items", async (bool? includeInactive, bool? belowMinimum, string? search, AppDbContext db, CancellationToken ct) =>
        {
            var q = db.StockItems.AsNoTracking().Where(s => includeInactive == true || s.Active);
            if (belowMinimum == true) q = q.Where(s => s.MinimumQuantity > 0 && s.CurrentQuantity <= s.MinimumQuantity);
            if (!string.IsNullOrWhiteSpace(search)) q = q.Where(s => s.Name.ToLower().Contains(search.Trim().ToLower()));
            return (await q.OrderBy(s => s.Name).ToListAsync(ct)).Select(s => s.ToDto());
        });

        g.MapPost("/items", async (StockItemUpsertRequest req, HttpContext http, AppDbContext db, StockService stock, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            Guard.NotNegative(req.MinimumQuantity, "estoque mínimo");
            Guard.NotNegative(req.AverageCost, "custo");
            var item = new StockItem
            {
                Name = req.Name.Trim(), Unit = req.Unit, MinimumQuantity = req.MinimumQuantity,
                AverageCost = req.AverageCost, DefaultSupplierId = req.DefaultSupplierId, Active = req.Active
            };
            db.StockItems.Add(item);
            if (req.InitialQuantity is > 0)
                stock.Move(item, StockMovementType.Entrada, req.InitialQuantity.Value, req.AverageCost, "Saldo inicial", http.User.UserId());
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/stock/items/{item.Id}", item.ToDto());
        }).RequireAuthorization(Policies.Management);

        g.MapPut("/items/{id:guid}", async (Guid id, StockItemUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            Guard.NotNegative(req.MinimumQuantity, "estoque mínimo");
            Guard.NotNegative(req.AverageCost, "custo");
            var item = Guard.Found(await db.StockItems.FindAsync([id], ct), "Item de estoque");
            item.Name = req.Name.Trim();
            item.Unit = req.Unit;
            item.MinimumQuantity = req.MinimumQuantity;
            item.AverageCost = req.AverageCost;
            item.DefaultSupplierId = req.DefaultSupplierId;
            item.Active = req.Active;
            item.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return item.ToDto();
        }).RequireAuthorization(Policies.Management);

        g.MapPost("/items/{id:guid}/adjust", async (Guid id, StockAdjustRequest req, HttpContext http, AppDbContext db, StockService stock, CancellationToken ct) =>
        {
            var item = Guard.Found(await db.StockItems.FindAsync([id], ct), "Item de estoque");
            var userId = http.User.UserId();
            switch (req.Type)
            {
                case StockMovementType.Entrada:
                    Guard.Positive(req.Quantity, "quantidade");
                    stock.Move(item, StockMovementType.Entrada, req.Quantity, req.UnitCost ?? item.AverageCost, req.Reason ?? "Entrada manual", userId);
                    break;
                case StockMovementType.Perda:
                    Guard.Positive(req.Quantity, "quantidade");
                    stock.Move(item, StockMovementType.Perda, -req.Quantity, item.AverageCost, req.Reason ?? "Perda/desperdício", userId);
                    break;
                case StockMovementType.Ajuste:
                    Guard.NotNegative(req.Quantity, "saldo contado");
                    var diff = req.Quantity - item.CurrentQuantity;
                    if (diff == 0) return Results.Ok(item.ToDto());
                    stock.Move(item, StockMovementType.Ajuste, diff, item.AverageCost, req.Reason ?? "Inventário", userId);
                    break;
                case StockMovementType.Producao:
                    // Produção interna (ex.: massa de pastel, recheios preparados): soma ao estoque.
                    Guard.Positive(req.Quantity, "quantidade");
                    stock.Move(item, StockMovementType.Producao, req.Quantity, item.AverageCost, req.Reason ?? "Produção", userId);
                    break;
                default:
                    throw new DomainException("Tipo de movimentação não permitido aqui.");
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(item.ToDto());
        });

        g.MapGet("/movements", async (Guid? itemId, DateOnly? from, DateOnly? to, StockMovementType? type, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var q = db.StockMovements.AsNoTracking().Include(m => m.StockItem).AsQueryable();
            if (itemId is { } iid) q = q.Where(m => m.StockItemId == iid);
            if (type is { } t) q = q.Where(m => m.Type == t);
            var start = from ?? clock.Today.AddDays(-30);
            var end = to ?? clock.Today;
            var startUtc = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var endUtc = new DateTimeOffset(end.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            var list = await q.Where(m => m.CreatedAt >= startUtc && m.CreatedAt < endUtc)
                .OrderByDescending(m => m.CreatedAt).Take(2000).ToListAsync(ct);
            return list.Where(m => clock.LocalDate(m.CreatedAt) >= start && clock.LocalDate(m.CreatedAt) <= end).Select(m => m.ToDto());
        });

        MapSuppliers(app);
        MapPurchases(app);
    }

    private static void MapSuppliers(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/suppliers").WithTags("Estoque").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            (await db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct)).Select(s => s.ToDto()));

        g.MapPost("/", async (SupplierUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            var s = new Supplier { Name = req.Name.Trim(), Document = req.Document, Phone = req.Phone, Email = req.Email, Notes = req.Notes, Active = req.Active };
            db.Suppliers.Add(s);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/suppliers/{s.Id}", s.ToDto());
        }).RequireAuthorization(Policies.Management);

        g.MapPut("/{id:guid}", async (Guid id, SupplierUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            var s = Guard.Found(await db.Suppliers.FindAsync([id], ct), "Fornecedor");
            s.Name = req.Name.Trim();
            s.Document = req.Document;
            s.Phone = req.Phone;
            s.Email = req.Email;
            s.Notes = req.Notes;
            s.Active = req.Active;
            s.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return s.ToDto();
        }).RequireAuthorization(Policies.Management);
    }

    private static void MapPurchases(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/purchases").WithTags("Estoque").RequireAuthorization(Policies.Management);

        g.MapGet("/", async (DateOnly? from, DateOnly? to, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var start = from ?? clock.Today.AddDays(-30);
            var end = to ?? clock.Today;
            return (await db.Purchases.AsNoTracking()
                    .Include(p => p.Supplier).Include(p => p.Items).ThenInclude(i => i.StockItem)
                    .Where(p => p.Date >= start && p.Date <= end)
                    .OrderByDescending(p => p.Date).ThenByDescending(p => p.CreatedAt)
                    .AsSplitQuery().ToListAsync(ct))
                .Select(p => p.ToDto());
        });

        // Entrada de mercadoria: soma ao estoque, atualiza custo médio e gera a conta a pagar.
        g.MapPost("/", async (PurchaseCreateRequest req, HttpContext http, AppDbContext db, StockService stock, CancellationToken ct) =>
        {
            if (req.Items is not { Count: > 0 }) throw new DomainException("Inclua ao menos um item na compra.");
            var userId = http.User.UserId();
            Supplier? supplier = null;
            if (req.SupplierId is { } sid)
                supplier = Guard.Found(await db.Suppliers.FindAsync([sid], ct), "Fornecedor");

            var ids = req.Items.Select(i => i.StockItemId).Distinct().ToList();
            var items = await db.StockItems.Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);

            var purchase = new Purchase
            {
                SupplierId = supplier?.Id,
                Supplier = supplier,
                InvoiceNumber = req.InvoiceNumber,
                Date = req.Date,
                Notes = req.Notes,
                UserId = userId
            };
            db.Purchases.Add(purchase);

            foreach (var input in req.Items)
            {
                Guard.Positive(input.Quantity, "quantidade");
                Guard.NotNegative(input.UnitCost, "custo unitário");
                if (!items.TryGetValue(input.StockItemId, out var stockItem))
                    throw new DomainException("Item de estoque inexistente na compra.");
                var pi = new PurchaseItem { PurchaseId = purchase.Id, StockItemId = stockItem.Id, StockItem = stockItem, Quantity = input.Quantity, UnitCost = input.UnitCost };
                purchase.Items.Add(pi);
                db.PurchaseItems.Add(pi);
                stock.Move(stockItem, StockMovementType.Entrada, input.Quantity, input.UnitCost,
                    $"Compra{(string.IsNullOrWhiteSpace(req.InvoiceNumber) ? "" : " NF " + req.InvoiceNumber)}", userId, purchaseId: purchase.Id);
            }
            purchase.Total = purchase.Items.Sum(i => i.Total);

            if (req.RegisterExpense && purchase.Total > 0)
            {
                var entry = new FinancialEntry
                {
                    Type = FinancialEntryType.Despesa,
                    Category = "Fornecedores",
                    Description = $"Compra {supplier?.Name ?? "sem fornecedor"}{(string.IsNullOrWhiteSpace(req.InvoiceNumber) ? "" : " - NF " + req.InvoiceNumber)}",
                    Amount = purchase.Total,
                    DueDate = req.DueDate ?? req.Date,
                    SupplierId = supplier?.Id,
                    UserId = userId
                };
                if (req.AlreadyPaid) entry.MarkPaid(req.Date, req.PaymentMethod);
                db.FinancialEntries.Add(entry);
                purchase.FinancialEntryId = entry.Id;
            }

            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/purchases/{purchase.Id}", purchase.ToDto());
        });
    }
}
