using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/catalog", async (AppDbContext db, CancellationToken ct) =>
        {
            var categories = await db.Categories.AsNoTracking().Where(c => c.Active)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
            var products = await ProductQuery(db).Where(p => p.Active).ToListAsync(ct);
            var groups = await db.AddonGroups.AsNoTracking().Include(g => g.Addons.Where(a => a.Active))
                .Where(g => g.Active).ToListAsync(ct);
            return new CatalogResponse(DateTimeOffset.UtcNow,
                categories.Select(c => c.ToDto()).ToList(),
                products.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => p.ToDto()).ToList(),
                groups.OrderBy(g => g.Name).Select(g => g.ToDto()).ToList());
        }).WithTags("Cardápio").RequireAuthorization();

        MapCategories(app);
        MapProducts(app);
        MapAddonGroups(app);
    }

    private static IQueryable<Product> ProductQuery(AppDbContext db) =>
        db.Products.AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Sizes)
            .Include(p => p.Recipe).ThenInclude(r => r.StockItem)
            .Include(p => p.AddonGroups)
            .AsSplitQuery();

    private static void MapCategories(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/categories").WithTags("Cardápio").RequireAuthorization();

        g.MapGet("/", async (bool? includeInactive, AppDbContext db, CancellationToken ct) =>
            (await db.Categories.AsNoTracking().Where(c => includeInactive == true || c.Active)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct)).Select(c => c.ToDto()));

        g.MapPost("/", async (CategoryUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            var c = new Category { Name = req.Name.Trim(), SortOrder = req.SortOrder, Color = req.Color, Active = req.Active };
            db.Categories.Add(c);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/categories/{c.Id}", c.ToDto());
        }).RequireAuthorization(Policies.Management);

        g.MapPut("/{id:guid}", async (Guid id, CategoryUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Required(req.Name, "nome");
            var c = Guard.Found(await db.Categories.FindAsync([id], ct), "Categoria");
            c.Name = req.Name.Trim();
            c.SortOrder = req.SortOrder;
            c.Color = req.Color;
            c.Active = req.Active;
            c.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return c.ToDto();
        }).RequireAuthorization(Policies.Management);

        g.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var c = Guard.Found(await db.Categories.FindAsync([id], ct), "Categoria");
            if (await db.Products.AnyAsync(p => p.CategoryId == id, ct))
                c.Active = false; // mantém o histórico; só esconde do PDV
            else
                db.Categories.Remove(c);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Management);
    }

    private static void MapProducts(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/products").WithTags("Cardápio").RequireAuthorization();

        g.MapGet("/", async (bool? includeInactive, Guid? categoryId, string? search, AppDbContext db, CancellationToken ct) =>
        {
            var q = ProductQuery(db).Where(p => includeInactive == true || p.Active);
            if (categoryId is { } cid) q = q.Where(p => p.CategoryId == cid);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim().ToLower();
                q = q.Where(p => p.Name.ToLower().Contains(s) || p.Code == search || p.Barcode == search);
            }
            return (await q.OrderBy(p => p.Name).ToListAsync(ct)).Select(p => p.ToDto());
        });

        g.MapGet("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
            Guard.Found(await ProductQuery(db).FirstOrDefaultAsync(p => p.Id == id, ct), "Produto").ToDto());

        g.MapPost("/", async (ProductUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var p = new Product { Name = req.Name?.Trim() ?? string.Empty };
            db.Products.Add(p);
            await ApplyAsync(p, req, db, ct);
            await db.SaveChangesAsync(ct);
            var saved = await ProductQuery(db).FirstAsync(x => x.Id == p.Id, ct);
            return Results.Created($"/api/products/{p.Id}", saved.ToDto());
        }).RequireAuthorization(Policies.Management);

        g.MapPut("/{id:guid}", async (Guid id, ProductUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var p = Guard.Found(await db.Products
                .Include(x => x.Sizes).Include(x => x.Recipe).Include(x => x.AddonGroups)
                .AsSplitQuery()
                .FirstOrDefaultAsync(x => x.Id == id, ct), "Produto");
            await ApplyAsync(p, req, db, ct);
            p.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return (await ProductQuery(db).FirstAsync(x => x.Id == id, ct)).ToDto();
        }).RequireAuthorization(Policies.Management);

        g.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var p = Guard.Found(await db.Products.FindAsync([id], ct), "Produto");
            p.Active = false; // produtos vendidos ficam no histórico
            p.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Management);
    }

    private static async Task ApplyAsync(Product p, ProductUpsertRequest req, AppDbContext db, CancellationToken ct)
    {
        Guard.Required(req.Name, "nome");
        Guard.NotNegative(req.Price, "preço");
        if (!await db.Categories.AnyAsync(c => c.Id == req.CategoryId, ct))
            throw new DomainException("Escolha uma categoria válida.");

        p.Name = req.Name.Trim();
        p.Description = req.Description;
        p.Code = string.IsNullOrWhiteSpace(req.Code) ? null : req.Code.Trim();
        p.Barcode = string.IsNullOrWhiteSpace(req.Barcode) ? null : req.Barcode.Trim();
        p.CategoryId = req.CategoryId;
        p.Price = req.Price;
        p.SoldByWeight = req.SoldByWeight;
        p.PrintSector = req.PrintSector;
        p.Active = req.Active;
        p.Featured = req.Featured;
        p.SortOrder = req.SortOrder;

        // Tamanhos: atualiza os existentes pelo Id, cria os novos e remove os que saíram.
        var sizes = req.Sizes ?? [];
        foreach (var s in sizes)
        {
            Guard.Required(s.Name, "nome do tamanho");
            Guard.NotNegative(s.Price, "preço do tamanho");
            if (s.RecipeFactor <= 0) throw new DomainException("O fator da ficha técnica deve ser maior que zero.");
        }
        foreach (var old in p.Sizes.Where(x => sizes.All(s => s.Id != x.Id)).ToList())
        {
            p.Sizes.Remove(old);
            db.ProductSizes.Remove(old);
        }
        foreach (var s in sizes)
        {
            var existing = s.Id is { } sid ? p.Sizes.FirstOrDefault(x => x.Id == sid) : null;
            if (existing is null)
            {
                var size = new ProductSize { ProductId = p.Id, Name = s.Name.Trim(), Price = s.Price, RecipeFactor = s.RecipeFactor, SortOrder = s.SortOrder };
                p.Sizes.Add(size);
                db.ProductSizes.Add(size);
            }
            else
            {
                existing.Name = s.Name.Trim();
                existing.Price = s.Price;
                existing.RecipeFactor = s.RecipeFactor;
                existing.SortOrder = s.SortOrder;
            }
        }

        // Ficha técnica: substitui por completo.
        var recipe = (req.Recipe ?? []).Where(r => r.Quantity > 0)
            .GroupBy(r => (r.StockItemId, Size: string.IsNullOrWhiteSpace(r.SizeName) ? null : r.SizeName.Trim()))
            .Select(g => new RecipeItemInput(g.Key.StockItemId, g.Sum(x => x.Quantity), g.Key.Size)).ToList();
        var stockIds = recipe.Select(r => r.StockItemId).Distinct().ToList();
        if (await db.StockItems.CountAsync(s => stockIds.Contains(s.Id), ct) != stockIds.Count)
            throw new DomainException("A ficha técnica tem um insumo inexistente.");
        db.RecipeItems.RemoveRange(p.Recipe);
        p.Recipe.Clear();
        foreach (var r in recipe)
        {
            Guid? sizeId = null;
            if (r.SizeName is not null)
                sizeId = p.Sizes.FirstOrDefault(s => string.Equals(s.Name, r.SizeName, StringComparison.OrdinalIgnoreCase))?.Id
                         ?? throw new DomainException($"A ficha técnica cita o tamanho \"{r.SizeName}\", que não existe.");
            var item = new RecipeItem { ProductId = p.Id, ProductSizeId = sizeId, StockItemId = r.StockItemId, Quantity = r.Quantity };
            p.Recipe.Add(item);
            db.RecipeItems.Add(item);
        }

        // Grupos de complementos.
        var groupIds = (req.AddonGroupIds ?? []).Distinct().ToList();
        if (await db.AddonGroups.CountAsync(x => groupIds.Contains(x.Id), ct) != groupIds.Count)
            throw new DomainException("Grupo de complementos inexistente.");
        db.ProductAddonGroups.RemoveRange(p.AddonGroups);
        p.AddonGroups.Clear();
        for (var i = 0; i < groupIds.Count; i++)
        {
            var link = new ProductAddonGroup { ProductId = p.Id, AddonGroupId = groupIds[i], SortOrder = i };
            p.AddonGroups.Add(link);
            db.ProductAddonGroups.Add(link);
        }
    }

    private static void MapAddonGroups(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/addon-groups").WithTags("Cardápio").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            (await db.AddonGroups.AsNoTracking().Include(x => x.Addons).OrderBy(x => x.Name).ToListAsync(ct)).Select(x => x.ToDto()));

        g.MapPost("/", async (AddonGroupUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var group = new AddonGroup { Name = string.Empty };
            db.AddonGroups.Add(group);
            Apply(group, req, db);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/addon-groups/{group.Id}", group.ToDto());
        }).RequireAuthorization(Policies.Management);

        g.MapPut("/{id:guid}", async (Guid id, AddonGroupUpsertRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var group = Guard.Found(await db.AddonGroups.Include(x => x.Addons).FirstOrDefaultAsync(x => x.Id == id, ct), "Grupo de complementos");
            Apply(group, req, db);
            group.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return group.ToDto();
        }).RequireAuthorization(Policies.Management);

        g.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var group = Guard.Found(await db.AddonGroups.FindAsync([id], ct), "Grupo de complementos");
            group.Active = false;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Management);
    }

    private static void Apply(AddonGroup group, AddonGroupUpsertRequest req, AppDbContext db)
    {
        Guard.Required(req.Name, "nome do grupo");
        if (req.MinSelect < 0 || req.MaxSelect < 0 || req.FreeQuantity < 0)
            throw new DomainException("Mínimo, máximo e grátis não podem ser negativos.");
        if (req.MaxSelect > 0 && req.MinSelect > req.MaxSelect)
            throw new DomainException("O mínimo não pode ser maior que o máximo.");

        group.Name = req.Name.Trim();
        group.MinSelect = req.MinSelect;
        group.MaxSelect = req.MaxSelect;
        group.FreeQuantity = req.FreeQuantity;
        group.Active = req.Active;

        var addons = req.Addons ?? [];
        // Complementos que saíram ficam inativos para não quebrar pedidos antigos.
        foreach (var old in group.Addons.Where(a => addons.All(x => x.Id != a.Id)))
            old.Active = false;
        foreach (var a in addons)
        {
            Guard.Required(a.Name, "nome do complemento");
            Guard.NotNegative(a.Price, "preço do complemento");
            var existing = a.Id is { } aid ? group.Addons.FirstOrDefault(x => x.Id == aid) : null;
            if (existing is null)
            {
                existing = new Addon { AddonGroupId = group.Id, Name = a.Name.Trim() };
                group.Addons.Add(existing);
                db.Addons.Add(existing);
            }
            existing.Name = a.Name.Trim();
            existing.Price = a.Price;
            existing.Active = a.Active;
            existing.SortOrder = a.SortOrder;
            existing.StockItemId = a.StockItemId;
            existing.StockQuantity = a.StockQuantity;
        }
    }
}
