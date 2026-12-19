using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record CategoryDto(Guid Id, string Name, int SortOrder, string? Color, bool Active);

public sealed record CategoryUpsertRequest(string Name, int SortOrder, string? Color, bool Active = true);

public sealed record ProductSizeDto(Guid Id, string Name, decimal Price, decimal RecipeFactor, int SortOrder, decimal EstimatedCost);

public sealed record RecipeItemDto(Guid StockItemId, string? StockItemName, MeasureUnit? Unit, decimal Quantity, decimal? UnitCost, Guid? ProductSizeId, string? SizeName);

public sealed record ProductDto(
    Guid Id,
    string Name,
    string? Description,
    string? Code,
    string? Barcode,
    Guid CategoryId,
    string? CategoryName,
    decimal Price,
    bool SoldByWeight,
    PrintSector PrintSector,
    bool Active,
    bool Featured,
    int SortOrder,
    decimal EstimatedCost,
    IReadOnlyList<ProductSizeDto> Sizes,
    IReadOnlyList<RecipeItemDto> Recipe,
    IReadOnlyList<Guid> AddonGroupIds);

public sealed record ProductSizeInput(Guid? Id, string Name, decimal Price, decimal RecipeFactor = 1m, int SortOrder = 0);

/// <summary>SizeName vincula o insumo a um tamanho específico (pelo nome, pois tamanhos novos ainda não têm Id).</summary>
public sealed record RecipeItemInput(Guid StockItemId, decimal Quantity, string? SizeName = null);

public sealed record ProductUpsertRequest(
    string Name,
    string? Description,
    string? Code,
    string? Barcode,
    Guid CategoryId,
    decimal Price,
    bool SoldByWeight,
    PrintSector PrintSector,
    bool Active,
    bool Featured,
    int SortOrder,
    IReadOnlyList<ProductSizeInput>? Sizes,
    IReadOnlyList<RecipeItemInput>? Recipe,
    IReadOnlyList<Guid>? AddonGroupIds);

public sealed record AddonDto(Guid Id, string Name, decimal Price, bool Active, int SortOrder, Guid? StockItemId, decimal StockQuantity);

public sealed record AddonGroupDto(Guid Id, string Name, int MinSelect, int MaxSelect, int FreeQuantity, bool Active, IReadOnlyList<AddonDto> Addons);

public sealed record AddonInput(Guid? Id, string Name, decimal Price, bool Active = true, int SortOrder = 0, Guid? StockItemId = null, decimal StockQuantity = 0);

public sealed record AddonGroupUpsertRequest(string Name, int MinSelect, int MaxSelect, int FreeQuantity, bool Active, IReadOnlyList<AddonInput> Addons);

/// <summary>Cardápio completo para o PDV. É guardado no cache local para vender sem internet.</summary>
public sealed record CatalogResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyList<ProductDto> Products,
    IReadOnlyList<AddonGroupDto> AddonGroups);
