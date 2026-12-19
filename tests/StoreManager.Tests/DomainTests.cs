using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Enums;
using StoreManager.Domain.Services;

namespace StoreManager.Tests;

public class OrderTests
{
    private static Order OrderWith(params (decimal Price, decimal Qty, decimal AddonPerUnit)[] items)
    {
        var order = new Order();
        foreach (var (price, qty, addon) in items)
        {
            var item = new OrderItem { ProductName = "Item", UnitPrice = price, Quantity = qty };
            if (addon > 0) item.Addons.Add(new OrderItemAddon { Name = "Adicional", UnitPrice = addon, Quantity = 1 });
            order.Items.Add(item);
        }
        order.Recalculate();
        return order;
    }

    [Fact]
    public void Total_soma_itens_com_adicionais_descontos_e_taxas()
    {
        var order = OrderWith((18m, 2, 1.5m), (6m, 1, 0));
        order.Discount = 5;
        order.ServiceFee = 4;
        order.DeliveryFee = 3;
        order.Recalculate();

        Assert.Equal(45m, order.Subtotal);
        Assert.Equal(47m, order.Total);
    }

    [Fact]
    public void Item_cancelado_nao_entra_no_total()
    {
        var order = OrderWith((10m, 1, 0), (5m, 1, 0));
        order.Items[1].Status = OrderItemStatus.Cancelado;
        order.Recalculate();
        Assert.Equal(10m, order.Total);
    }

    [Fact]
    public void Desconto_nao_passa_do_subtotal()
    {
        var order = OrderWith((10m, 1, 0));
        order.Discount = 50;
        order.Recalculate();
        Assert.Equal(0m, order.Total);
    }

    [Fact]
    public void Dinheiro_acima_do_restante_vira_troco()
    {
        var order = OrderWith((39m, 1, 0));
        order.AddPayment(PaymentMethod.Pix, 10);
        var cash = order.AddPayment(PaymentMethod.Dinheiro, 50);

        Assert.Equal(29m, cash.Amount);
        Assert.Equal(21m, cash.Change);
        Assert.Equal(0m, order.RemainingAmount);
    }

    [Fact]
    public void Cartao_nao_pode_passar_do_restante()
    {
        var order = OrderWith((20m, 1, 0));
        Assert.Throws<DomainException>(() => order.AddPayment(PaymentMethod.CartaoCredito, 25));
    }

    [Fact]
    public void Nao_fecha_pedido_com_saldo_em_aberto()
    {
        var order = OrderWith((20m, 1, 0));
        order.AddPayment(PaymentMethod.Pix, 10);
        Assert.Throws<DomainException>(() => order.Close(null));
    }

    [Fact]
    public void Fecha_pedido_pago_e_bloqueia_novos_pagamentos()
    {
        var order = OrderWith((20m, 1, 0));
        order.AddPayment(PaymentMethod.CartaoDebito, 20);
        order.Close(null);

        Assert.Equal(OrderStatus.Finalizado, order.Status);
        Assert.Throws<DomainException>(() => order.AddPayment(PaymentMethod.Dinheiro, 1));
    }

    [Fact]
    public void Cancelamento_exige_motivo()
    {
        var order = OrderWith((20m, 1, 0));
        Assert.Throws<DomainException>(() => order.Cancel(" ", null));
        order.Cancel("Cliente desistiu", null);
        Assert.Equal(OrderStatus.Cancelado, order.Status);
    }
}

public class AddonPricingTests
{
    private static Addon A(string name, decimal price) => new() { Name = name, Price = price };

    [Fact]
    public void Gratis_aplicam_primeiro_nos_mais_caros()
    {
        var group = new AddonGroup { Name = "Complementos", MaxSelect = 5, FreeQuantity = 2 };
        var priced = AddonPricing.Price(group,
        [
            new AddonSelection(A("Leite em pó", 2m), 1),
            new AddonSelection(A("Granola", 1.5m), 1),
            new AddonSelection(A("Nutella", 5m), 1)
        ]);

        Assert.Equal(1.5m, priced.Sum(p => p.UnitPrice * p.Quantity));
        Assert.Contains(priced, p => p.Name == "Nutella" && p.UnitPrice == 0);
    }

    [Fact]
    public void Divide_quantidade_entre_gratis_e_cobrado()
    {
        var group = new AddonGroup { Name = "Frutas", FreeQuantity = 1 };
        var priced = AddonPricing.Price(group, [new AddonSelection(A("Morango", 3m), 3)]);

        Assert.Equal(2, priced.Count);
        Assert.Equal(6m, priced.Sum(p => p.UnitPrice * p.Quantity));
    }

    [Fact]
    public void Respeita_minimo_e_maximo()
    {
        var group = new AddonGroup { Name = "Base", MinSelect = 1, MaxSelect = 2 };
        Assert.Throws<DomainException>(() => AddonPricing.Price(group, []));
        Assert.Throws<DomainException>(() => AddonPricing.Price(group, [new AddonSelection(A("X", 1), 3)]));
    }
}

public class PixPayloadTests
{
    [Fact]
    public void Gera_payload_do_exemplo_do_manual_do_banco_central()
    {
        var payload = PixPayload.Build("123e4567-e12b-12d1-a456-426655440000", "Fulano de Tal", "BRASILIA");
        Assert.Equal(
            "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D",
            payload);
    }

    [Fact]
    public void Inclui_valor_e_remove_acentos()
    {
        var payload = PixPayload.Build("12345678900", "Açaí da Praça", "São Paulo", 18.5m, "PED12");
        Assert.Contains("540518.50", payload);
        Assert.Contains("5913Acai da Praca", payload);
        Assert.Contains("6009Sao Paulo", payload);
        var crc = PixPayload.Crc16(payload[..^4]).ToString("X4");
        Assert.EndsWith(crc, payload);
    }
}

public class CashAndStockTests
{
    [Fact]
    public void Esperado_no_caixa_considera_fundo_vendas_sangria_e_suprimento()
    {
        var session = new CashSession { OpeningAmount = 100 };
        session.Movements.Add(new CashMovement { Type = CashMovementType.Sangria, Amount = 50, Reason = "Depósito" });
        session.Movements.Add(new CashMovement { Type = CashMovementType.Suprimento, Amount = 20, Reason = "Troco" });

        session.Close(Guid.NewGuid(), counted: 300, cashSales: 225, notes: null);

        Assert.Equal(295m, session.ExpectedAmount);
        Assert.Equal(5m, session.Difference);
        Assert.Throws<DomainException>(() => session.Close(Guid.NewGuid(), 0, 0, null));
    }

    [Fact]
    public void Entrada_recalcula_custo_medio_ponderado()
    {
        var item = new StockItem { Name = "Polpa", CurrentQuantity = 10, AverageCost = 2 };
        item.Apply(10, 4);
        Assert.Equal(20, item.CurrentQuantity);
        Assert.Equal(3m, item.AverageCost);

        item.Apply(-5);
        Assert.Equal(15, item.CurrentQuantity);
        Assert.Equal(3m, item.AverageCost);
    }

    [Fact]
    public void Alerta_de_estoque_minimo()
    {
        var item = new StockItem { Name = "Copo", CurrentQuantity = 10, MinimumQuantity = 10 };
        Assert.True(item.IsBelowMinimum);
        item.Apply(1, 0.3m);
        Assert.False(item.IsBelowMinimum);
    }

    [Fact]
    public void Periodo_anterior_e_variacao_percentual()
    {
        var (from, to) = Metrics.PreviousPeriod(new DateOnly(2026, 12, 13), new DateOnly(2026, 12, 19));
        Assert.Equal(new DateOnly(2026, 12, 6), from);
        Assert.Equal(new DateOnly(2026, 12, 12), to);
        Assert.Equal(50m, Metrics.PercentChange(100, 150));
        Assert.Null(Metrics.PercentChange(0, 150));
    }
}
