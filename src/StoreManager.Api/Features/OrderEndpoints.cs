using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Api.Services;
using StoreManager.Contracts;
using StoreManager.Domain.Enums;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/orders").WithTags("Pedidos e comandas").RequireAuthorization();

        g.MapGet("/", async (bool? open, OrderStatus? status, DateOnly? from, DateOnly? to, OrderType? type, AppDbContext db, StoreClock clock, CancellationToken ct) =>
        {
            var q = db.Orders.AsNoTracking().Include(o => o.Items).ThenInclude(i => i.Addons).Include(o => o.Payments).AsQueryable();
            if (open == true)
            {
                q = q.Where(o => o.Status != OrderStatus.Finalizado && o.Status != OrderStatus.Cancelado);
            }
            else
            {
                var start = from ?? clock.Today;
                var end = to ?? start;
                q = q.Where(o => o.BusinessDate >= start && o.BusinessDate <= end);
            }
            if (status is { } s) q = q.Where(o => o.Status == s);
            if (type is { } t) q = q.Where(o => o.Type == t);
            var list = await q.OrderByDescending(o => o.CreatedAt).Take(1000).AsSplitQuery().ToListAsync(ct);
            return list.Select(o => o.ToDto());
        });

        g.MapGet("/{id:guid}", async (Guid id, OrderService orders, CancellationToken ct) =>
            (await orders.GetAsync(id, ct)).ToDto());

        g.MapPost("/", async (OrderCreateRequest req, HttpContext http, OrderService orders, CancellationToken ct) =>
        {
            var order = await orders.CreateAsync(req, http.User.UserId(), ct);
            return Results.Created($"/api/orders/{order.Id}", order.ToDto());
        });

        g.MapPut("/{id:guid}", async (Guid id, OrderUpdateRequest req, OrderService orders, CancellationToken ct) =>
            (await orders.UpdateAsync(id, req, ct)).ToDto());

        g.MapPost("/{id:guid}/items", async (Guid id, IReadOnlyList<OrderItemInput> items, OrderService orders, CancellationToken ct) =>
            (await orders.AddItemsAsync(id, items, ct)).ToDto());

        g.MapDelete("/{id:guid}/items/{itemId:guid}", async (Guid id, Guid itemId, OrderService orders, CancellationToken ct) =>
            (await orders.CancelItemAsync(id, itemId, ct)).ToDto());

        g.MapPatch("/{id:guid}/status", async (Guid id, OrderStatusRequest req, OrderService orders, CancellationToken ct) =>
            (await orders.SetStatusAsync(id, req.Status, ct)).ToDto());

        g.MapPost("/{id:guid}/payments", async (Guid id, PaymentRequest req, HttpContext http, OrderService orders, CancellationToken ct) =>
            (await orders.AddPaymentAsync(id, req, http.User.UserId(), ct)).ToDto())
            .RequireAuthorization(Policies.Cashier);

        g.MapDelete("/{id:guid}/payments/{paymentId:guid}", async (Guid id, Guid paymentId, OrderService orders, CancellationToken ct) =>
            (await orders.RemovePaymentAsync(id, paymentId, ct)).ToDto())
            .RequireAuthorization(Policies.Cashier);

        g.MapPost("/{id:guid}/close", async (Guid id, HttpContext http, OrderService orders, CancellationToken ct) =>
            (await orders.CloseAsync(id, http.User.UserId(), ct)).ToDto())
            .RequireAuthorization(Policies.Cashier);

        g.MapPost("/{id:guid}/cancel", async (Guid id, CancelRequest req, HttpContext http, OrderService orders, CancellationToken ct) =>
            (await orders.CancelAsync(id, req.Reason, http.User.UserId(), ct)).ToDto())
            .RequireAuthorization(Policies.Management);

        g.MapPost("/sync", async (OfflineSaleRequest req, HttpContext http, OrderService orders, CancellationToken ct) =>
            (await orders.SyncOfflineAsync(req, http.User.UserId(), ct)).ToDto())
            .RequireAuthorization(Policies.Cashier);

        // Painel da cozinha (KDS): itens pendentes e em preparo dos pedidos abertos.
        var k = app.MapGroup("/api/kitchen").WithTags("Cozinha").RequireAuthorization();

        k.MapGet("/", async (PrintSector? sector, AppDbContext db, CancellationToken ct) =>
        {
            var orders = await db.Orders.AsNoTracking().Include(o => o.Items).ThenInclude(i => i.Addons)
                .Where(o => o.Status == OrderStatus.Aberto || o.Status == OrderStatus.EmPreparo)
                .OrderBy(o => o.CreatedAt).AsSplitQuery().ToListAsync(ct);
            return orders
                .Select(o => new KitchenTicketDto(o.Id, o.Number, o.Type, o.Identifier, o.CustomerName, o.CreatedAt,
                    o.Items.Where(i => i.Status is OrderItemStatus.Pendente or OrderItemStatus.EmPreparo
                                       && i.PrintSector != PrintSector.Nenhum
                                       && (sector == null || i.PrintSector == sector))
                        .OrderBy(i => i.CreatedAt).Select(i => i.ToDto()).ToList()))
                .Where(t => t.Items.Count > 0)
                .ToList();
        });

        k.MapPatch("/items/{itemId:guid}", async (Guid itemId, KitchenItemStatusRequest req, AppDbContext db, CancellationToken ct) =>
        {
            var item = Guard.Found(await db.OrderItems.FindAsync([itemId], ct), "Item");
            var order = await db.Orders.Include(o => o.Items).FirstAsync(o => o.Id == item.OrderId, ct);
            order.EnsureOpen();
            item.Status = req.Status;
            if (order.Status == OrderStatus.Aberto && req.Status == OrderItemStatus.EmPreparo)
                order.Status = OrderStatus.EmPreparo;
            var active = order.Items.Where(i => i.Status != OrderItemStatus.Cancelado && i.PrintSector != PrintSector.Nenhum).ToList();
            if (active.Count > 0 && active.All(i => i.Status is OrderItemStatus.Pronto or OrderItemStatus.Entregue))
                order.Status = OrderStatus.Pronto;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
