using StoreManager.Contracts;
using StoreManager.Domain.Enums;
using StoreManager.Printing;

namespace StoreManager.Tests;

public class PrintingTests
{
    [Fact]
    public void Pair_alinha_valor_a_direita()
    {
        var line = TextLayout.Pair("Subtotal", "39,00", 20);
        Assert.Equal(20, line.Length);
        Assert.StartsWith("Subtotal", line);
        Assert.EndsWith("39,00", line);
    }

    [Fact]
    public void Wrap_quebra_por_palavra()
    {
        var lines = TextLayout.Wrap("açaí com granola e leite em pó", 12).ToList();
        Assert.All(lines, l => Assert.True(l.Length <= 12));
        Assert.Equal("açaí com granola e leite em pó", string.Join(' ', lines));
    }

    [Fact]
    public void Cupom_comeca_com_inicializacao_e_termina_com_corte()
    {
        var store = new StoreSettingsDto("Açaí da Praça", null, null, null, null, null, "Volte sempre", null, null, null, 0, 0, 0);
        var item = new OrderItemDto(Guid.NewGuid(), Guid.NewGuid(), null, "Açaí 500 ml", 1, 18, 19.5m, "sem leite", OrderItemStatus.Pendente,
            PrintSector.Cozinha, [new OrderItemAddonDto(Guid.NewGuid(), "Granola", 1.5m, 1)]);
        var order = new OrderDto(Guid.NewGuid(), 7, new DateOnly(2026, 12, 19), OrderType.Balcao, OrderStatus.Finalizado, "Maria",
            null, null, null, null, null, 19.5m, 0, 0, 0, 19.5m, 20, 0, 0.5m, DateTimeOffset.Now, DateTimeOffset.Now, null, false,
            [item], [new PaymentDto(Guid.NewGuid(), PaymentMethod.Dinheiro, 19.5m, 20, 0.5m, DateTimeOffset.Now)]);

        var bytes = ReceiptRenderer.CustomerReceipt(order, store, new PrinterProfile());

        Assert.Equal(new byte[] { 0x1B, 0x40 }, bytes[..2]);
        Assert.Equal(new byte[] { 0x1D, 0x56, 66, 0 }, bytes[^4..]);
        var text = System.Text.Encoding.GetEncoding(850).GetString(bytes);
        Assert.Contains("PEDIDO 7", text);
        Assert.Contains("Granola", text);
        Assert.Contains("Troco", text);
    }

    [Fact]
    public void Qr_code_usa_comando_gs_k()
    {
        var bytes = new EscPosBuilder().QrCode("teste").ToArray();
        var sequence = new byte[] { 0x1D, 0x28, 0x6B };
        Assert.True(IndexOf(bytes, sequence) >= 0);
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        return -1;
    }
}
