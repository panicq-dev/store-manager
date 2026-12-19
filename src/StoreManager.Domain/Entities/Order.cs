using StoreManager.Domain.Common;
using StoreManager.Domain.Enums;

namespace StoreManager.Domain.Entities;

/// <summary>Comanda/pedido. Serve para balcão, mesa, delivery e retirada.</summary>
public class Order : Entity
{
    /// <summary>Número sequencial do dia, exibido na comanda e na cozinha.</summary>
    public int Number { get; set; }
    public DateOnly BusinessDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public OrderType Type { get; set; } = OrderType.Balcao;
    public OrderStatus Status { get; set; } = OrderStatus.Aberto;
    /// <summary>Mesa, número da ficha/comanda física ou nome do cliente no balcão.</summary>
    public string? Identifier { get; set; }
    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? Notes { get; set; }

    public decimal Discount { get; set; }
    public decimal ServiceFee { get; set; }
    public decimal DeliveryFee { get; set; }

    public decimal Subtotal { get; private set; }
    public decimal Total { get; private set; }
    /// <summary>Custo estimado (CMV) calculado pela ficha técnica no fechamento.</summary>
    public decimal EstimatedCost { get; set; }

    public Guid? CashSessionId { get; set; }
    public Guid? OpenedByUserId { get; set; }
    public Guid? ClosedByUserId { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset? CanceledAt { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>Indica que o pedido foi criado sem internet e sincronizado depois.</summary>
    public bool CreatedOffline { get; set; }

    public List<OrderItem> Items { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];

    public bool IsClosed => Status is OrderStatus.Finalizado or OrderStatus.Cancelado;
    public decimal PaidAmount => Payments.Sum(p => p.Amount);
    public decimal ChangeAmount => Payments.Sum(p => p.Change);
    public decimal RemainingAmount => Math.Max(Total - PaidAmount, 0);

    public void Recalculate()
    {
        foreach (var item in Items)
            item.Recalculate();

        Subtotal = Items.Where(i => i.Status != OrderItemStatus.Cancelado).Sum(i => i.Total);
        if (Discount < 0) Discount = 0;
        if (Discount > Subtotal) Discount = Subtotal;
        Total = Math.Round(Subtotal - Discount + ServiceFee + DeliveryFee, 2);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void EnsureOpen()
    {
        if (IsClosed)
            throw new DomainException($"O pedido #{Number} já está {Status.ToString().ToLowerInvariant()}.");
    }

    /// <summary>Registra um pagamento. Em dinheiro, o valor acima do restante vira troco.</summary>
    public Payment AddPayment(PaymentMethod method, decimal amountTendered, Guid? userId = null)
    {
        EnsureOpen();
        if (amountTendered <= 0)
            throw new DomainException("O valor do pagamento deve ser maior que zero.");

        Recalculate();
        var remaining = RemainingAmount;
        if (remaining <= 0)
            throw new DomainException("O pedido já está totalmente pago.");

        decimal change = 0;
        var amount = amountTendered;
        if (amountTendered > remaining)
        {
            if (method != PaymentMethod.Dinheiro)
                throw new DomainException("Somente pagamentos em dinheiro podem gerar troco.");
            change = amountTendered - remaining;
            amount = remaining;
        }

        var payment = new Payment
        {
            OrderId = Id,
            Method = method,
            Amount = Math.Round(amount, 2),
            Tendered = Math.Round(amountTendered, 2),
            Change = Math.Round(change, 2),
            UserId = userId
        };
        Payments.Add(payment);
        return payment;
    }

    public void Close(Guid? userId)
    {
        EnsureOpen();
        Recalculate();
        if (Items.All(i => i.Status == OrderItemStatus.Cancelado))
            throw new DomainException("Não é possível fechar um pedido sem itens.");
        if (RemainingAmount > 0)
            throw new DomainException($"Faltam {RemainingAmount:C} para quitar o pedido.");

        Status = OrderStatus.Finalizado;
        ClosedByUserId = userId;
        ClosedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Cancela o pedido. Pedidos já finalizados também podem ser cancelados (estorno),
    /// e quem chama deve devolver o estoque e desfazer fiado/pontos.</summary>
    public void Cancel(string reason, Guid? userId)
    {
        if (Status == OrderStatus.Cancelado)
            throw new DomainException($"O pedido #{Number} já está cancelado.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Informe o motivo do cancelamento.");
        Status = OrderStatus.Cancelado;
        CancelReason = reason;
        CanceledAt = DateTimeOffset.UtcNow;
        ClosedByUserId = userId;
    }
}

public class OrderItem : Entity
{
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductSizeId { get; set; }
    /// <summary>Nome gravado no momento da venda (com o tamanho), para o histórico não mudar.</summary>
    public required string ProductName { get; set; }
    /// <summary>Quantidade; em produtos por peso, é o peso em kg.</summary>
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public string? Notes { get; set; }
    public OrderItemStatus Status { get; set; } = OrderItemStatus.Pendente;
    public PrintSector PrintSector { get; set; }
    public decimal Total { get; private set; }
    public List<OrderItemAddon> Addons { get; set; } = [];

    public decimal AddonsPerUnit => Addons.Sum(a => a.UnitPrice * a.Quantity);

    public void Recalculate()
    {
        Total = Status == OrderItemStatus.Cancelado
            ? 0
            : Math.Round((UnitPrice + AddonsPerUnit) * Quantity, 2);
    }
}

public class OrderItemAddon : Entity
{
    public Guid OrderItemId { get; set; }
    public Guid AddonId { get; set; }
    public required string Name { get; set; }
    /// <summary>Preço cobrado (zero quando entra nos complementos grátis do grupo).</summary>
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; } = 1;
}

public class Payment : Entity
{
    public Guid OrderId { get; set; }
    public PaymentMethod Method { get; set; }
    /// <summary>Valor abatido do pedido.</summary>
    public decimal Amount { get; set; }
    /// <summary>Valor entregue pelo cliente.</summary>
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public Guid? CashSessionId { get; set; }
    public Guid? UserId { get; set; }
}
