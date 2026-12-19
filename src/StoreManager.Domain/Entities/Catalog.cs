using StoreManager.Domain.Common;
using StoreManager.Domain.Enums;

namespace StoreManager.Domain.Entities;

public class Category : Entity
{
    public required string Name { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Cor em hexadecimal para os botões do PDV.</summary>
    public string? Color { get; set; }
    public bool Active { get; set; } = true;
    public List<Product> Products { get; set; } = [];
}

/// <summary>Item do cardápio. Produtos preparados (açaí, pastel) baixam insumos pela ficha técnica;
/// produtos de revenda (refrigerante) têm uma ficha com 1 unidade do próprio item de estoque.</summary>
public class Product : Entity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public string? Code { get; set; }
    public string? Barcode { get; set; }
    public Guid CategoryId { get; set; }
    public Category? Category { get; set; }
    public decimal Price { get; set; }
    /// <summary>Vendido por peso (ex.: açaí self-service por quilo). Nesse caso Price é o preço do kg.</summary>
    public bool SoldByWeight { get; set; }
    public PrintSector PrintSector { get; set; } = PrintSector.Cozinha;
    public bool Active { get; set; } = true;
    public bool Featured { get; set; }
    public int SortOrder { get; set; }

    public List<ProductSize> Sizes { get; set; } = [];
    public List<RecipeItem> Recipe { get; set; } = [];
    public List<ProductAddonGroup> AddonGroups { get; set; } = [];
}

/// <summary>Tamanhos/variações com preço próprio (ex.: açaí 300 ml, 500 ml, 700 ml).
/// O fator multiplica as quantidades da ficha técnica.</summary>
public class ProductSize : Entity
{
    public Guid ProductId { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public decimal RecipeFactor { get; set; } = 1m;
    public int SortOrder { get; set; }
}

/// <summary>Ficha técnica: quanto de cada insumo um produto consome.
/// Sem tamanho, vale para todos e é multiplicada pelo fator do tamanho (ex.: polpa de açaí).
/// Com tamanho, vale só para ele e não é multiplicada (ex.: copo de 500 ml).</summary>
public class RecipeItem : Entity
{
    public Guid ProductId { get; set; }
    public Guid? ProductSizeId { get; set; }
    public Guid StockItemId { get; set; }
    public StockItem? StockItem { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>Grupo de complementos/adicionais (ex.: "Frutas", "Coberturas", "Escolha até 3").</summary>
public class AddonGroup : Entity
{
    public required string Name { get; set; }
    public int MinSelect { get; set; }
    /// <summary>0 = sem limite.</summary>
    public int MaxSelect { get; set; }
    /// <summary>Quantidade de itens grátis no grupo (ex.: 3 complementos inclusos, demais cobrados).</summary>
    public int FreeQuantity { get; set; }
    public bool Active { get; set; } = true;
    public List<Addon> Addons { get; set; } = [];
}

public class Addon : Entity
{
    public Guid AddonGroupId { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
    /// <summary>Insumo baixado do estoque quando o adicional é vendido (opcional).</summary>
    public Guid? StockItemId { get; set; }
    public decimal StockQuantity { get; set; }
}

public class ProductAddonGroup
{
    public Guid ProductId { get; set; }
    public Guid AddonGroupId { get; set; }
    public AddonGroup? AddonGroup { get; set; }
    public int SortOrder { get; set; }
}
