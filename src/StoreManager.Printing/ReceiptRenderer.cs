using System.Globalization;
using StoreManager.Contracts;
using StoreManager.Domain.Enums;

namespace StoreManager.Printing;

public sealed record PrinterProfile(int Columns = 48, PrinterCodePage CodePage = PrinterCodePage.Cp850, bool OpenDrawerOnCash = true);

/// <summary>Layouts de impressão: cupom do cliente (não fiscal), via da cozinha e fechamento de caixa.</summary>
public static class ReceiptRenderer
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private static string Money(decimal v) => v.ToString("N2", PtBr);
    private static string Qty(decimal v) => v == Math.Floor(v) ? v.ToString("0", PtBr) : v.ToString("0.###", PtBr);

    public static string TypeLabel(OrderType type) => type switch
    {
        OrderType.Balcao => "BALCÃO",
        OrderType.Mesa => "MESA",
        OrderType.Delivery => "DELIVERY",
        OrderType.Retirada => "RETIRADA",
        _ => type.ToString().ToUpperInvariant()
    };

    public static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Dinheiro => "Dinheiro",
        PaymentMethod.Pix => "Pix",
        PaymentMethod.CartaoDebito => "Cartão de débito",
        PaymentMethod.CartaoCredito => "Cartão de crédito",
        PaymentMethod.ValeRefeicao => "Vale-refeição",
        PaymentMethod.Fiado => "Fiado",
        _ => "Outro"
    };

    public static byte[] CustomerReceipt(OrderDto order, StoreSettingsDto store, PrinterProfile profile,
        string? pixPayload = null, DateTimeOffset? printedAt = null)
    {
        var p = new EscPosBuilder(profile.Columns, profile.CodePage);
        p.Align(Align.Center).Bold().Size(1, 2).Line(store.StoreName).Size().Bold(false);
        if (!string.IsNullOrWhiteSpace(store.LegalName)) p.Line(store.LegalName);
        if (!string.IsNullOrWhiteSpace(store.Document)) p.Line($"CNPJ/CPF: {store.Document}");
        if (!string.IsNullOrWhiteSpace(store.Address)) p.Wrapped(store.Address);
        if (!string.IsNullOrWhiteSpace(store.Phone)) p.Line($"Tel: {store.Phone}");
        p.Separator();
        p.Bold().Size(2, 2).Line($"PEDIDO {order.Number}").Size().Bold(false);
        p.Line($"{TypeLabel(order.Type)}{(string.IsNullOrWhiteSpace(order.Identifier) ? "" : " - " + order.Identifier)}");
        p.Line((printedAt ?? DateTimeOffset.Now).ToString("dd/MM/yyyy HH:mm", PtBr));
        p.Line("DOCUMENTO NÃO FISCAL");
        p.Separator().Align(Align.Left);

        foreach (var item in order.Items.Where(i => i.Status != OrderItemStatus.Cancelado))
        {
            var qty = Qty(item.Quantity);
            p.Bold().Pair($"{qty}x {item.ProductName}", Money(item.Total)).Bold(false);
            if (item.Quantity != 1)
                p.Line($"   {qty} x {Money(item.UnitPrice + item.Addons.Sum(a => a.UnitPrice * a.Quantity))}");
            foreach (var a in item.Addons)
                p.Pair($"   + {(a.Quantity > 1 ? a.Quantity + "x " : "")}{a.Name}", a.UnitPrice > 0 ? Money(a.UnitPrice * a.Quantity) : "");
            if (!string.IsNullOrWhiteSpace(item.Notes)) p.Wrapped($"   Obs: {item.Notes}");
        }

        p.Separator();
        p.Pair("Subtotal", Money(order.Subtotal));
        if (order.Discount > 0) p.Pair("Desconto", "-" + Money(order.Discount));
        if (order.ServiceFee > 0) p.Pair("Taxa de serviço", Money(order.ServiceFee));
        if (order.DeliveryFee > 0) p.Pair("Taxa de entrega", Money(order.DeliveryFee));
        p.Bold().Size(1, 2).Pair("TOTAL", "R$ " + Money(order.Total)).Size().Bold(false);

        if (order.Payments.Count > 0)
        {
            p.Separator();
            foreach (var pay in order.Payments)
                p.Pair(PaymentLabel(pay.Method), Money(pay.Method == PaymentMethod.Dinheiro ? pay.Tendered : pay.Amount));
            if (order.ChangeAmount > 0) p.Bold().Pair("Troco", Money(order.ChangeAmount)).Bold(false);
        }

        if (order.Type == OrderType.Delivery)
        {
            p.Separator();
            p.Bold().Line("ENTREGA").Bold(false);
            if (!string.IsNullOrWhiteSpace(order.CustomerName)) p.Line(order.CustomerName);
            if (!string.IsNullOrWhiteSpace(order.CustomerPhone)) p.Line(order.CustomerPhone);
            if (!string.IsNullOrWhiteSpace(order.DeliveryAddress)) p.Wrapped(order.DeliveryAddress);
        }

        if (!string.IsNullOrWhiteSpace(order.Notes)) p.Separator().Wrapped($"Obs: {order.Notes}");

        if (!string.IsNullOrWhiteSpace(pixPayload) && order.RemainingAmount > 0)
        {
            p.Separator().Align(Align.Center).Bold().Line($"PAGUE COM PIX: R$ {Money(order.RemainingAmount)}").Bold(false);
            p.QrCode(pixPayload).Line();
        }

        p.Align(Align.Center);
        if (!string.IsNullOrWhiteSpace(store.ReceiptFooter)) p.Separator().Wrapped(store.ReceiptFooter);
        return p.Cut().ToArray();
    }

    /// <summary>Via de produção: letras grandes, sem preços, com complementos e observações em destaque.</summary>
    public static byte[] KitchenTicket(OrderDto order, IEnumerable<OrderItemDto> items, string sectorName, PrinterProfile profile,
        DateTimeOffset? printedAt = null)
    {
        var p = new EscPosBuilder(profile.Columns, profile.CodePage);
        p.Align(Align.Center).Bold().Size(2, 2).Line($"#{order.Number}").Size(1, 2)
            .Line($"{TypeLabel(order.Type)}{(string.IsNullOrWhiteSpace(order.Identifier) ? "" : " - " + order.Identifier)}")
            .Size().Bold(false);
        p.Line($"{sectorName.ToUpperInvariant()} - {(printedAt ?? DateTimeOffset.Now).ToString("dd/MM HH:mm", PtBr)}");
        p.Separator().Align(Align.Left);
        foreach (var item in items)
        {
            p.Bold().Size(1, 2).Wrapped($"{Qty(item.Quantity)}x {item.ProductName}", profile.Columns).Size().Bold(false);
            foreach (var a in item.Addons)
                p.Line($"   + {(a.Quantity > 1 ? a.Quantity + "x " : "")}{a.Name}");
            if (!string.IsNullOrWhiteSpace(item.Notes))
                p.Bold().Wrapped($"   >> {item.Notes}").Bold(false);
            p.Line();
        }
        if (!string.IsNullOrWhiteSpace(order.Notes)) p.Separator().Bold().Wrapped($"OBS: {order.Notes}").Bold(false);
        return p.Cut().ToArray();
    }

    public static byte[] CashReport(CashSessionDto s, StoreSettingsDto store, PrinterProfile profile)
    {
        var p = new EscPosBuilder(profile.Columns, profile.CodePage);
        p.Align(Align.Center).Bold().Line(store.StoreName).Line(s.Status == CashSessionStatus.Fechado ? "FECHAMENTO DE CAIXA" : "PARCIAL DE CAIXA").Bold(false);
        p.Separator().Align(Align.Left);
        p.Pair("Operador", s.OpenedByName ?? "-");
        p.Pair("Abertura", s.OpenedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", PtBr));
        if (s.ClosedAt is { } closed) p.Pair("Fechamento", closed.ToLocalTime().ToString("dd/MM/yyyy HH:mm", PtBr));
        p.Pair("Pedidos", s.OrdersCount.ToString(PtBr));
        p.Separator().Bold().Line("VENDAS POR FORMA DE PAGAMENTO").Bold(false);
        foreach (var pay in s.Payments) p.Pair($"{PaymentLabel(pay.Method)} ({pay.Count})", Money(pay.Amount));
        p.Bold().Pair("Total vendido", Money(s.TotalSales)).Bold(false);
        p.Separator().Bold().Line("DINHEIRO NA GAVETA").Bold(false);
        p.Pair("Fundo de troco", Money(s.OpeningAmount));
        foreach (var m in s.Movements)
            p.Pair($"{(m.Type == CashMovementType.Sangria ? "Sangria" : "Suprimento")}: {m.Reason}",
                (m.Type == CashMovementType.Sangria ? "-" : "+") + Money(m.Amount));
        p.Bold().Pair("Esperado", Money(s.ExpectedAmount)).Bold(false);
        if (s.CountedAmount is { } counted)
        {
            p.Pair("Contado", Money(counted));
            p.Bold().Pair("Diferença", Money(s.Difference ?? 0)).Bold(false);
        }
        p.Feed(2).Align(Align.Center).Line("_________________________").Line("Assinatura");
        return p.Cut().ToArray();
    }
}
