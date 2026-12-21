namespace StoreManager.Core.Data;

/// <summary>Categoria do cardápio (ex.: Açaí, Pastéis, Bebidas).</summary>
public sealed class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public List<Product> Products { get; set; } = [];
}

public sealed class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Linha curta embaixo do nome (ex.: "Copo de 300 ml").</summary>
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    /// <summary>Nome do arquivo da foto dentro da pasta de fotos do app.</summary>
    public string? PhotoFile { get; set; }
    /// <summary>Mostra o selo "Popular" e aparece primeiro.</summary>
    public bool Popular { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>Montagem do produto (tamanhos, complementos...) em JSON. Vazio = vende direto, sem montar.</summary>
    public string? OptionsJson { get; set; }
    public bool HasOptions => !string.IsNullOrEmpty(OptionsJson);
}

public enum OrderType { Balcao, Mesa, Delivery, Retirada }

public enum SaleStatus { Aberta, Paga, Cancelada }

public enum PaymentMethod { Dinheiro, Cartao, Pix }

/// <summary>Uma venda (pedido). Fica "Aberta" quando salva para depois e "Paga" ao receber.</summary>
public sealed class Sale
{
    public int Id { get; set; }
    /// <summary>Número do pedido no dia (#001, #002...).</summary>
    public int Number { get; set; }
    public DateOnly BusinessDate { get; set; }
    public OrderType Type { get; set; }
    /// <summary>Número da comanda (quando o pedido foi lançado numa comanda).</summary>
    public int? TabNumber { get; set; }
    /// <summary>Mesa, nome do cliente ou endereço, conforme o tipo.</summary>
    public string? CustomerName { get; set; }
    /// <summary>Cliente cadastrado (quando a venda foi ligada a um). A venda fica no histórico dele.</summary>
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public SaleStatus Status { get; set; } = SaleStatus.Aberta;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? PaidAt { get; set; }
    /// <summary>Quando a cozinha terminou. Pago e sem isso = "em andamento" na aba Pedidos.</summary>
    public DateTime? DoneAt { get; set; }
    /// <summary>Quantas vezes o papel da cozinha já saiu (para marcar "2ª via").</summary>
    public int KitchenPrints { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public decimal AmountReceived { get; set; }
    public decimal Change { get; set; }
    /// <summary>Quando o pagamento passou pela integração: "Mercado Pago" ou "PagBank".</summary>
    public string? PaymentProvider { get; set; }
    /// <summary>Código do pagamento na empresa da maquininha (para conferir depois).</summary>
    public string? PaymentReference { get; set; }
    public string? UserName { get; set; }
    public List<SaleItem> Items { get; set; } = [];

    public decimal Subtotal => Items.Sum(i => i.Total);

    public void Recalculate() => Total = Math.Max(0, Items.Sum(i => i.Total) - Discount);
}

public sealed class SaleItem
{
    public int Id { get; set; }
    public int SaleId { get; set; }
    public int? ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    /// <summary>Escolhas da montagem, com o preço já somado em <see cref="UnitPrice"/>. Ex.: "500 ml · Granola, Banana · Nutella".</summary>
    public string? Options { get; set; }
    /// <summary>Observação do item. Ex.: "sem granola", "bem frito".</summary>
    public string? Notes { get; set; }
    public decimal Total => UnitPrice * Quantity;
}

/// <summary>Cliente cadastrado. As vendas ligadas a ele formam o histórico.</summary>
public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Um turno de caixa: abre com o troco da gaveta e fecha com a contagem do dinheiro.</summary>
public sealed class CashSession
{
    public int Id { get; set; }
    public DateTime OpenedAt { get; set; } = DateTime.Now;
    public string? OpenedBy { get; set; }
    public decimal OpeningAmount { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    /// <summary>Quanto deveria ter na gaveta ao fechar (troco + dinheiro das vendas + suprimentos − sangrias).</summary>
    public decimal ExpectedCash { get; set; }
    /// <summary>Quanto foi contado na gaveta ao fechar.</summary>
    public decimal CountedCash { get; set; }
    public decimal SalesTotal { get; set; }
    public string? Notes { get; set; }
    public List<CashMovement> Movements { get; set; } = [];

    public bool IsOpen => ClosedAt is null;
    public decimal Difference => CountedCash - ExpectedCash;
}

public enum CashMovementKind { Suprimento, Sangria }

/// <summary>Dinheiro colocado (suprimento) ou tirado (sangria) da gaveta durante o turno.</summary>
public sealed class CashMovement
{
    public int Id { get; set; }
    public int CashSessionId { get; set; }
    public CashMovementKind Kind { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Saída de dinheiro: compras, contas, salário...</summary>
public sealed class Expense
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "Outros";
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public sealed class User
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Configurações simples em chave/valor (nome da loja etc.).</summary>
public sealed class Setting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}
