using Microsoft.EntityFrameworkCore;
using Npgsql;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Domain.Services;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Services;

/// <summary>Regras de comanda/PDV: montar itens com tamanhos e complementos, pagamentos,
/// fechamento com baixa de estoque, fiado e pontos de fidelidade.</summary>
public sealed class OrderService(AppDbContext db, StockService stock, StoreClock clock)
{
    public Task<Order?> FindAsync(Guid id, CancellationToken ct) =>
        db.Orders
            .Include(o => o.Items).ThenInclude(i => i.Addons)
            .Include(o => o.Payments)
            .Include(o => o.Customer)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<Order> GetAsync(Guid id, CancellationToken ct) =>
        Guard.Found(await FindAsync(id, ct), "Pedido");

    public async Task<Order> CreateAsync(OrderCreateRequest req, Guid? userId, CancellationToken ct)
    {
        if (req.Id is { } existingId && await db.Orders.AnyAsync(o => o.Id == existingId, ct))
            return await GetAsync(existingId, ct);

        var order = new Order
        {
            Type = req.Type,
            Identifier = req.Identifier?.Trim(),
            CustomerName = req.CustomerName?.Trim(),
            CustomerPhone = req.CustomerPhone?.Trim(),
            DeliveryAddress = req.DeliveryAddress?.Trim(),
            Notes = req.Notes,
            OpenedByUserId = userId,
            BusinessDate = clock.Today
        };
        if (req.Id is { } id) order.Id = id;

        await ApplyCustomerAsync(order, req.CustomerId, ct);

        if (req.Type == OrderType.Delivery)
        {
            var settings = await db.StoreSettings.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            order.DeliveryFee = req.DeliveryFee ?? settings?.DefaultDeliveryFee ?? 0;
            if (string.IsNullOrWhiteSpace(order.DeliveryAddress) && order.Customer is { } c)
                order.DeliveryAddress = string.Join(" - ", new[] { c.Address, c.Neighborhood }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }
        else
        {
            order.DeliveryFee = req.DeliveryFee ?? 0;
        }

        db.Orders.Add(order);
        foreach (var input in req.Items ?? [])
            await AddItemAsync(order, input, ct);

        order.Recalculate();
        await SaveWithNumberAsync(order, ct);
        return order;
    }

    public async Task<Order> AddItemsAsync(Guid orderId, IReadOnlyList<OrderItemInput> items, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        order.EnsureOpen();
        if (items.Count == 0) throw new DomainException("Informe ao menos um item.");
        foreach (var input in items)
            await AddItemAsync(order, input, ct);
        order.Recalculate();
        if (order.Status is OrderStatus.Pronto) order.Status = OrderStatus.EmPreparo;
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> CancelItemAsync(Guid orderId, Guid itemId, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        order.EnsureOpen();
        var item = Guard.Found(order.Items.FirstOrDefault(i => i.Id == itemId), "Item");
        item.Status = OrderItemStatus.Cancelado;
        order.Recalculate();
        if (order.PaidAmount > order.Total)
            throw new DomainException("O valor já pago ficaria maior que o total. Estorne um pagamento antes.");
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> UpdateAsync(Guid orderId, OrderUpdateRequest req, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        order.EnsureOpen();
        Guard.NotNegative(req.Discount, "desconto");
        Guard.NotNegative(req.ServiceFee, "taxa de serviço");
        Guard.NotNegative(req.DeliveryFee, "taxa de entrega");

        order.Identifier = req.Identifier?.Trim();
        order.CustomerName = req.CustomerName?.Trim();
        order.CustomerPhone = req.CustomerPhone?.Trim();
        order.DeliveryAddress = req.DeliveryAddress?.Trim();
        order.Notes = req.Notes;
        order.Discount = req.Discount;
        order.ServiceFee = req.ServiceFee;
        order.DeliveryFee = req.DeliveryFee;
        await ApplyCustomerAsync(order, req.CustomerId, ct);
        order.Recalculate();
        if (order.PaidAmount > order.Total)
            throw new DomainException("O valor já pago ficaria maior que o total. Estorne um pagamento antes.");
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> SetStatusAsync(Guid orderId, OrderStatus status, CancellationToken ct)
    {
        if (status is OrderStatus.Finalizado or OrderStatus.Cancelado)
            throw new DomainException("Use as ações de fechar ou cancelar o pedido.");
        var order = await GetAsync(orderId, ct);
        order.EnsureOpen();
        order.Status = status;
        if (status == OrderStatus.Pronto)
            foreach (var i in order.Items.Where(i => i.Status is OrderItemStatus.Pendente or OrderItemStatus.EmPreparo))
                i.Status = OrderItemStatus.Pronto;
        order.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> AddPaymentAsync(Guid orderId, PaymentRequest req, Guid? userId, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        var session = await RequireOpenCashAsync(ct);
        if (req.Method == PaymentMethod.Fiado && order.CustomerId is null)
            throw new DomainException("Para vender no fiado, vincule um cliente ao pedido.");

        var payment = order.AddPayment(req.Method, req.Amount, userId);
        payment.CashSessionId = session.Id;
        order.CashSessionId ??= session.Id;
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> RemovePaymentAsync(Guid orderId, Guid paymentId, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        order.EnsureOpen();
        var payment = Guard.Found(order.Payments.FirstOrDefault(p => p.Id == paymentId), "Pagamento");
        order.Payments.Remove(payment);
        db.Payments.Remove(payment);
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> CloseAsync(Guid orderId, Guid? userId, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        order.Close(userId);
        await AfterCloseAsync(order, userId, ct);
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> CancelAsync(Guid orderId, string reason, Guid? userId, CancellationToken ct)
    {
        var order = await GetAsync(orderId, ct);
        var wasFinalized = order.Status == OrderStatus.Finalizado;
        order.Cancel(reason, userId);
        foreach (var item in order.Items) item.Status = OrderItemStatus.Cancelado;

        if (wasFinalized)
        {
            await stock.ReverseOrderAsync(order, userId, ct);
            if (order.Customer is { } customer)
            {
                customer.Balance -= order.Payments.Where(p => p.Method == PaymentMethod.Fiado).Sum(p => p.Amount);
                var settings = await db.StoreSettings.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
                if (settings?.LoyaltyPointsPerReal > 0)
                    customer.LoyaltyPoints = Math.Max(0, customer.LoyaltyPoints - Math.Floor(order.Total * settings.LoyaltyPointsPerReal));
            }
        }
        await db.SaveChangesAsync(ct);
        return order;
    }

    /// <summary>Recebe uma venda feita offline. Se o Id já existe, devolve o pedido sem duplicar.</summary>
    public async Task<Order> SyncOfflineAsync(OfflineSaleRequest req, Guid? userId, CancellationToken ct)
    {
        if (await db.Orders.AnyAsync(o => o.Id == req.Id, ct))
            return await GetAsync(req.Id, ct);

        var createdAt = req.CreatedAt.ToUniversalTime();
        var order = new Order
        {
            Id = req.Id,
            CreatedAt = createdAt,
            BusinessDate = clock.LocalDate(createdAt),
            Type = req.Type,
            Identifier = req.Identifier,
            CustomerName = req.CustomerName,
            Notes = req.Notes,
            Discount = req.Discount,
            DeliveryFee = req.DeliveryFee,
            OpenedByUserId = userId,
            CreatedOffline = true
        };
        await ApplyCustomerAsync(order, req.CustomerId, ct);
        db.Orders.Add(order);
        foreach (var input in req.Items)
            await AddItemAsync(order, input, ct);
        order.Recalculate();

        var session = await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Aberto, ct);
        order.CashSessionId = session?.Id;
        foreach (var p in req.Payments)
        {
            if (p.Method == PaymentMethod.Fiado && order.CustomerId is null)
                throw new DomainException("Venda no fiado precisa de cliente.");
            var payment = order.AddPayment(p.Method, p.Amount, userId);
            payment.CashSessionId = session?.Id;
            payment.CreatedAt = createdAt;
            db.Payments.Add(payment);
        }

        order.Close(userId);
        order.ClosedAt = createdAt;
        await AfterCloseAsync(order, userId, ct);
        await SaveWithNumberAsync(order, ct);
        return order;
    }

    private async Task AfterCloseAsync(Order order, Guid? userId, CancellationToken ct)
    {
        order.EstimatedCost = await stock.ConsumeForOrderAsync(order, userId, ct);
        foreach (var item in order.Items.Where(i => i.Status != OrderItemStatus.Cancelado))
            item.Status = OrderItemStatus.Entregue;

        if (order.Customer is { } customer)
        {
            customer.Balance += order.Payments.Where(p => p.Method == PaymentMethod.Fiado).Sum(p => p.Amount);
            var settings = await db.StoreSettings.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (settings?.LoyaltyPointsPerReal > 0)
                customer.LoyaltyPoints += Math.Floor(order.Total * settings.LoyaltyPointsPerReal);
        }
    }

    public async Task<CashSession> RequireOpenCashAsync(CancellationToken ct) =>
        await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Aberto, ct)
        ?? throw new DomainException("Abra o caixa antes de receber pagamentos.");

    private async Task ApplyCustomerAsync(Order order, Guid? customerId, CancellationToken ct)
    {
        if (customerId is null)
        {
            order.CustomerId = null;
            order.Customer = null;
            return;
        }
        var customer = Guard.Found(await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct), "Cliente");
        order.CustomerId = customer.Id;
        order.Customer = customer;
        order.CustomerName ??= customer.Name;
        order.CustomerPhone ??= customer.Phone;
    }

    private async Task AddItemAsync(Order order, OrderItemInput input, CancellationToken ct)
    {
        Guard.Positive(input.Quantity, "quantidade");
        var product = await db.Products
            .Include(p => p.Sizes)
            .Include(p => p.AddonGroups).ThenInclude(g => g.AddonGroup!).ThenInclude(g => g.Addons)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == input.ProductId, ct)
            ?? throw new DomainException("Produto não encontrado.");
        if (!product.Active) throw new DomainException($"\"{product.Name}\" está inativo no cardápio.");
        if (!product.SoldByWeight && input.Quantity != Math.Floor(input.Quantity))
            throw new DomainException($"\"{product.Name}\" é vendido por unidade.");

        var name = product.Name;
        var price = product.Price;
        if (input.ProductSizeId is { } sizeId)
        {
            var size = product.Sizes.FirstOrDefault(s => s.Id == sizeId)
                       ?? throw new DomainException($"Tamanho inválido para \"{product.Name}\".");
            name = $"{product.Name} {size.Name}";
            price = size.Price;
        }
        else if (product.Sizes.Count > 0)
        {
            throw new DomainException($"Escolha o tamanho de \"{product.Name}\".");
        }

        var item = new OrderItem
        {
            OrderId = order.Id,
            ProductId = product.Id,
            ProductSizeId = input.ProductSizeId,
            ProductName = name,
            Quantity = input.Quantity,
            UnitPrice = price,
            Notes = input.Notes,
            PrintSector = product.PrintSector
        };
        if (input.Id is { } itemId) item.Id = itemId;

        var requested = (input.Addons ?? []).Where(a => a.Quantity > 0).ToList();
        var groups = product.AddonGroups.Select(g => g.AddonGroup!).Where(g => g.Active).ToList();
        var allowed = groups.SelectMany(g => g.Addons.Select(a => (Group: g, Addon: a))).ToDictionary(x => x.Addon.Id);
        foreach (var r in requested)
            if (!allowed.TryGetValue(r.AddonId, out var found) || !found.Addon.Active)
                throw new DomainException($"Complemento inválido para \"{product.Name}\".");

        foreach (var group in groups)
        {
            var selections = requested.Where(r => allowed[r.AddonId].Group.Id == group.Id)
                .GroupBy(r => r.AddonId)
                .Select(g => new AddonSelection(allowed[g.Key].Addon, g.Sum(x => x.Quantity)))
                .ToList();
            foreach (var priced in AddonPricing.Price(group, selections))
                item.Addons.Add(new OrderItemAddon
                {
                    OrderItemId = item.Id,
                    AddonId = priced.AddonId,
                    Name = priced.Name,
                    UnitPrice = priced.UnitPrice,
                    Quantity = priced.Quantity
                });
        }

        item.Recalculate();
        order.Items.Add(item);
        db.OrderItems.Add(item);
    }

    /// <summary>Numera o pedido no dia. Em caso de corrida entre dois caixas, tenta de novo.</summary>
    private async Task SaveWithNumberAsync(Order order, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            order.Number = 1 + (await db.Orders.Where(o => o.BusinessDate == order.BusinessDate)
                .MaxAsync(o => (int?)o.Number, ct) ?? 0);
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException ex) when (attempt < 4 && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await Task.Delay(50 * (attempt + 1), ct);
            }
        }
    }
}
