using Microsoft.EntityFrameworkCore;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Services;

/// <summary>Cardápio de exemplo de açaiteria e pastelaria, para testar o sistema sem cadastrar tudo à mão.</summary>
public sealed class DemoDataService(AppDbContext db, StockService stock)
{
    public async Task SeedAsync(Guid? userId, CancellationToken ct)
    {
        if (await db.Products.AnyAsync(ct))
            throw new DomainException("O cardápio já tem produtos. Os dados de exemplo só podem ser criados num cardápio vazio.");

        StockItem Item(string name, MeasureUnit unit, decimal qty, decimal min, decimal cost)
        {
            var item = new StockItem { Name = name, Unit = unit, MinimumQuantity = min, AverageCost = cost };
            db.StockItems.Add(item);
            stock.Move(item, StockMovementType.Entrada, qty, cost, "Saldo inicial (exemplo)", userId);
            return item;
        }

        // Insumos
        var polpa = Item("Polpa de açaí", MeasureUnit.Mililitro, 20000, 5000, 0.018m);
        var copo300 = Item("Copo 300 ml", MeasureUnit.Unidade, 200, 50, 0.25m);
        var copo500 = Item("Copo 500 ml", MeasureUnit.Unidade, 200, 50, 0.32m);
        var copo700 = Item("Copo 700 ml", MeasureUnit.Unidade, 200, 50, 0.40m);
        var leiteEmPo = Item("Leite em pó", MeasureUnit.Grama, 2000, 500, 0.045m);
        var granola = Item("Granola", MeasureUnit.Grama, 3000, 500, 0.03m);
        var leiteCond = Item("Leite condensado", MeasureUnit.Grama, 3000, 800, 0.028m);
        var morango = Item("Morango", MeasureUnit.Grama, 2000, 500, 0.035m);
        var banana = Item("Banana", MeasureUnit.Grama, 3000, 500, 0.008m);
        var nutella = Item("Creme de avelã", MeasureUnit.Grama, 1500, 400, 0.09m);
        var pacoca = Item("Paçoca", MeasureUnit.Unidade, 100, 20, 0.35m);
        var massa = Item("Massa de pastel", MeasureUnit.Unidade, 150, 40, 0.60m);
        var carne = Item("Carne moída temperada", MeasureUnit.Grama, 5000, 1500, 0.045m);
        var queijo = Item("Queijo mussarela", MeasureUnit.Grama, 4000, 1000, 0.05m);
        var frango = Item("Frango desfiado", MeasureUnit.Grama, 4000, 1000, 0.035m);
        var oleo = Item("Óleo de fritura", MeasureUnit.Mililitro, 18000, 4000, 0.009m);
        var coca = Item("Refrigerante lata", MeasureUnit.Unidade, 96, 24, 2.60m);
        var agua = Item("Água mineral 500 ml", MeasureUnit.Unidade, 48, 12, 1.10m);
        var caldo = Item("Caldo de cana (litro)", MeasureUnit.Litro, 30, 8, 3.00m);

        // Categorias
        var catAcai = new Category { Name = "Açaí", SortOrder = 0, Color = "#6B2D8B" };
        var catPastel = new Category { Name = "Pastéis", SortOrder = 1, Color = "#E0A100" };
        var catBebidas = new Category { Name = "Bebidas", SortOrder = 2, Color = "#1E88E5" };
        db.Categories.AddRange(catAcai, catPastel, catBebidas);

        // Complementos
        var frutas = new AddonGroup { Name = "Frutas", MaxSelect = 3, FreeQuantity = 1 };
        frutas.Addons.Add(new Addon { AddonGroupId = frutas.Id, Name = "Banana", Price = 2, StockItemId = banana.Id, StockQuantity = 40, SortOrder = 0 });
        frutas.Addons.Add(new Addon { AddonGroupId = frutas.Id, Name = "Morango", Price = 3, StockItemId = morango.Id, StockQuantity = 40, SortOrder = 1 });
        var acomp = new AddonGroup { Name = "Acompanhamentos", MaxSelect = 6, FreeQuantity = 3 };
        acomp.Addons.Add(new Addon { AddonGroupId = acomp.Id, Name = "Leite em pó", Price = 2, StockItemId = leiteEmPo.Id, StockQuantity = 20, SortOrder = 0 });
        acomp.Addons.Add(new Addon { AddonGroupId = acomp.Id, Name = "Granola", Price = 2, StockItemId = granola.Id, StockQuantity = 25, SortOrder = 1 });
        acomp.Addons.Add(new Addon { AddonGroupId = acomp.Id, Name = "Leite condensado", Price = 2, StockItemId = leiteCond.Id, StockQuantity = 30, SortOrder = 2 });
        acomp.Addons.Add(new Addon { AddonGroupId = acomp.Id, Name = "Paçoca", Price = 2, StockItemId = pacoca.Id, StockQuantity = 1, SortOrder = 3 });
        var premium = new AddonGroup { Name = "Cremes especiais", MaxSelect = 2 };
        premium.Addons.Add(new Addon { AddonGroupId = premium.Id, Name = "Creme de avelã", Price = 5, StockItemId = nutella.Id, StockQuantity = 30 });
        db.AddonGroups.AddRange(frutas, acomp, premium);

        Product P(string name, Category cat, decimal price, PrintSector sector, bool featured = false, string? description = null)
        {
            var p = new Product { Name = name, CategoryId = cat.Id, Price = price, PrintSector = sector, Featured = featured, Description = description };
            db.Products.Add(p);
            return p;
        }

        void Recipe(Product p, StockItem item, decimal qty, ProductSize? size = null) =>
            p.Recipe.Add(new RecipeItem { ProductId = p.Id, StockItemId = item.Id, Quantity = qty, ProductSizeId = size?.Id });

        // Açaí no copo com tamanhos
        var acai = P("Açaí no copo", catAcai, 0, PrintSector.Cozinha, featured: true, description: "Monte do seu jeito");
        var s300 = new ProductSize { ProductId = acai.Id, Name = "300 ml", Price = 14, RecipeFactor = 1, SortOrder = 0 };
        var s500 = new ProductSize { ProductId = acai.Id, Name = "500 ml", Price = 20, RecipeFactor = 1.66m, SortOrder = 1 };
        var s700 = new ProductSize { ProductId = acai.Id, Name = "700 ml", Price = 26, RecipeFactor = 2.33m, SortOrder = 2 };
        acai.Sizes.AddRange([s300, s500, s700]);
        Recipe(acai, polpa, 250);
        Recipe(acai, copo300, 1, s300);
        Recipe(acai, copo500, 1, s500);
        Recipe(acai, copo700, 1, s700);
        acai.AddonGroups.Add(new ProductAddonGroup { ProductId = acai.Id, AddonGroupId = frutas.Id, SortOrder = 0 });
        acai.AddonGroups.Add(new ProductAddonGroup { ProductId = acai.Id, AddonGroupId = acomp.Id, SortOrder = 1 });
        acai.AddonGroups.Add(new ProductAddonGroup { ProductId = acai.Id, AddonGroupId = premium.Id, SortOrder = 2 });

        // Açaí self-service por quilo
        var acaiKg = P("Açaí self-service (kg)", catAcai, 69.90m, PrintSector.Nenhum, description: "Pese e informe o peso em kg");
        acaiKg.SoldByWeight = true;
        Recipe(acaiKg, polpa, 800);

        // Pastéis
        var pCarne = P("Pastel de carne", catPastel, 9, PrintSector.Cozinha, featured: true);
        Recipe(pCarne, massa, 1); Recipe(pCarne, carne, 90); Recipe(pCarne, oleo, 30);
        var pQueijo = P("Pastel de queijo", catPastel, 9, PrintSector.Cozinha, featured: true);
        Recipe(pQueijo, massa, 1); Recipe(pQueijo, queijo, 80); Recipe(pQueijo, oleo, 30);
        var pFrango = P("Pastel de frango com queijo", catPastel, 11, PrintSector.Cozinha);
        Recipe(pFrango, massa, 1); Recipe(pFrango, frango, 70); Recipe(pFrango, queijo, 40); Recipe(pFrango, oleo, 30);

        // Bebidas (revenda e caldo de cana)
        var refri = P("Refrigerante lata", catBebidas, 6, PrintSector.Nenhum, featured: true);
        Recipe(refri, coca, 1);
        var aguaP = P("Água mineral", catBebidas, 4, PrintSector.Nenhum);
        Recipe(aguaP, agua, 1);
        var caldoP = P("Caldo de cana", catBebidas, 0, PrintSector.Bar);
        var c300 = new ProductSize { ProductId = caldoP.Id, Name = "300 ml", Price = 7, RecipeFactor = 1, SortOrder = 0 };
        var c500 = new ProductSize { ProductId = caldoP.Id, Name = "500 ml", Price = 10, RecipeFactor = 1.66m, SortOrder = 1 };
        caldoP.Sizes.AddRange([c300, c500]);
        Recipe(caldoP, caldo, 0.3m);

        db.Suppliers.Add(new Supplier { Name = "Distribuidora de Açaí (exemplo)", Phone = "11999990000" });
        await db.SaveChangesAsync(ct);
    }
}
