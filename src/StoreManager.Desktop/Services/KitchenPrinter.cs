using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Converters;

namespace StoreManager.Desktop.Services;

/// <summary>
/// Papelzinho da cozinha (impressora térmica de cupom, 58 ou 80 mm): número grande, tipo, hora, nome e os itens
/// com cada complemento numa linha. Sem preço.
/// </summary>
public sealed class KitchenPrinter(StoreService store)
{
    public string PrinterName { get => store.GetSetting("print.queue"); set => store.SetSetting("print.queue", value); }
    public int PaperMm { get => store.GetSetting("print.width", "80") == "58" ? 58 : 80; set => store.SetSetting("print.width", value == 58 ? "58" : "80"); }
    /// <summary>Imprimir sozinho quando o pedido é pago.</summary>
    public bool AutoPrint { get => store.GetSetting("print.auto") == "1"; set => store.SetSetting("print.auto", value ? "1" : "0"); }

    public static List<string> Printers()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .Select(q => q.FullName).OrderBy(n => n).ToList();
        }
        catch (Exception) { return []; }
    }

    /// <summary>Imprime o pedido. Lança <see cref="StoreException"/> com uma mensagem clara se não der.</summary>
    /// <summary>
    /// Imprime o pedido. Com <paramref name="onlyNew"/>, imprime só os itens que acabaram de entrar na comanda
    /// (marcado "MAIS ITENS"), sem repetir o que a cozinha já recebeu.
    /// </summary>
    public void Print(Sale sale, IReadOnlyList<SaleItem>? onlyNew = null)
    {
        if (onlyNew is not null)
        {
            PrintDocument(Build(sale, 0, onlyNew), $"Comanda {sale.TabNumber}");
            return;
        }
        var copy = store.MarkKitchenPrinted(sale.Id);
        PrintDocument(Build(sale, copy), $"Pedido #{sale.Number:000}");
    }

    public void PrintTest() => PrintDocument(Build(new Sale
    {
        Number = 0, Type = OrderType.Balcao, CreatedAt = DateTime.Now, CustomerName = "Teste de impressão",
        Items = [new SaleItem { Quantity = 1, ProductName = "Açaí no copo", Options = "500 ml · Granola, Banana · Nutella", Notes = "sem leite em pó" }]
    }, 0), "Teste");

    private void PrintDocument(FlowDocument doc, string title)
    {
        var name = PrinterName;
        if (string.IsNullOrWhiteSpace(name))
            throw new StoreException("Escolha a impressora da cozinha em Configurações (engrenagem) > Impressora da cozinha.");
        try
        {
            using var server = new LocalPrintServer();
            var queue = server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .FirstOrDefault(q => q.FullName == name)
                ?? throw new StoreException($"A impressora \"{name}\" não foi encontrada. Ela está ligada? Confira em Configurações > Impressora da cozinha.");
            if (queue.IsOffline || queue.IsInError || queue.IsOutOfPaper)
                throw new StoreException($"A impressora \"{name}\" está {(queue.IsOutOfPaper ? "sem papel" : "desligada ou com erro")}.");
            var dialog = new PrintDialog { PrintQueue = queue };
            dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, title);
        }
        catch (StoreException) { throw; }
        catch (Exception ex) { throw new StoreException("Não consegui imprimir: " + ex.Message); }
    }

    private FlowDocument Build(Sale sale, int copy, IReadOnlyList<SaleItem>? onlyNew = null)
    {
        var items = onlyNew ?? sale.Items;
        // 1 mm = 96/25.4 px. Deixa uma margem de segurança porque a área impressa é menor que o papel.
        var width = (PaperMm - 6) * 96 / 25.4;
        var small = PaperMm == 58;
        var doc = new FlowDocument
        {
            PageWidth = width + 8, ColumnWidth = width, PagePadding = new Thickness(4, 0, 4, 0),
            FontFamily = new FontFamily("Segoe UI"), FontSize = small ? 11 : 13, Foreground = Brushes.Black, Background = Brushes.White,
        };

        Paragraph P(string text, double size, FontWeight weight, TextAlignment align = TextAlignment.Left, double top = 0) => new(new Run(text))
        {
            FontSize = size, FontWeight = weight, TextAlignment = align, Margin = new Thickness(0, top, 0, 0)
        };

        doc.Blocks.Add(P(store.StoreName.ToUpperInvariant(), small ? 10 : 11, FontWeights.Normal, TextAlignment.Center));
        if (onlyNew is not null) doc.Blocks.Add(P("*** MAIS ITENS ***", small ? 11 : 12, FontWeights.Bold, TextAlignment.Center, 2));
        if (copy > 0) doc.Blocks.Add(P($"*** {copy + 1}ª VIA ***", small ? 11 : 12, FontWeights.Bold, TextAlignment.Center, 2));
        doc.Blocks.Add(P(sale.TabNumber is { } tab ? $"COMANDA {tab}" : $"PEDIDO #{sale.Number:000}", small ? 24 : 30, FontWeights.Black, TextAlignment.Center, 2));
        doc.Blocks.Add(P($"{Labels.Of(sale.Type).ToUpperInvariant()}  ·  {DateTime.Now:HH:mm}", small ? 12 : 14, FontWeights.Bold, TextAlignment.Center));
        if (sale.TabNumber is not null) doc.Blocks.Add(P($"Pedido #{sale.Number:000}", small ? 10 : 11, FontWeights.Normal, TextAlignment.Center));
        if (!string.IsNullOrWhiteSpace(sale.CustomerName))
        {
            // Nos pedidos do WhatsApp o nome vem com pagamento e endereço: endereço e pagamento só importam na entrega.
            var parts = sale.CustomerName.Split(" · ");
            var shown = sale.Type == OrderType.Delivery ? parts : parts.Where(p => !p.StartsWith("WhatsApp")).Take(1);
            foreach (var part in shown) doc.Blocks.Add(P(part, small ? 11 : 13, FontWeights.SemiBold, TextAlignment.Center));
        }
        doc.Blocks.Add(Line());

        foreach (var item in items)
        {
            doc.Blocks.Add(P($"{item.Quantity}x {item.ProductName}", small ? 13 : 16, FontWeights.Bold, top: 4));
            if (!string.IsNullOrWhiteSpace(item.Options))
                foreach (var group in item.Options.Split(" · "))
                    foreach (var choice in group.Split(", "))
                        doc.Blocks.Add(new Paragraph(new Run("   + " + choice)) { FontSize = small ? 11 : 13, Margin = new Thickness(6, 0, 0, 0) });
            if (!string.IsNullOrWhiteSpace(item.Notes))
                doc.Blocks.Add(new Paragraph(new Run("OBS: " + item.Notes)) { FontSize = small ? 11 : 13, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 2, 0, 0) });
        }
        doc.Blocks.Add(Line());
        doc.Blocks.Add(P($"{items.Sum(i => i.Quantity)} item(ns)", small ? 10 : 11, FontWeights.Normal, TextAlignment.Center));
        doc.Blocks.Add(P(" ", 10, FontWeights.Normal, top: 12)); // espaço para o corte
        return doc;
    }

    private static Block Line() => new BlockUIContainer(new Border
    {
        BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 1.2), Margin = new Thickness(0, 6, 0, 2)
    });
}
