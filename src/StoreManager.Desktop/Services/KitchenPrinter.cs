using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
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
        catch (Exception)
        {
            // Plano B: a lista do Windows pelo jeito antigo.
            try { using var server = new LocalPrintServer(); return server.GetPrintQueues().Select(q => q.FullName).OrderBy(n => n).ToList(); }
            catch (Exception) { return []; }
        }
    }

    /// <summary>Imprime o pedido. Lança <see cref="StoreException"/> com uma mensagem clara se não der.</summary>
    /// <summary>
    /// Imprime o pedido. Com <paramref name="onlyNew"/>, imprime só os itens que acabaram de entrar na comanda
    /// (marcado "MAIS ITENS"), sem repetir o que a cozinha já recebeu. Só conta a via depois que imprimiu.
    /// </summary>
    public void Print(Sale sale, IReadOnlyList<SaleItem>? onlyNew = null)
    {
        if (onlyNew is { Count: 0 }) return;
        var copy = onlyNew is null ? store.KitchenPrintCount(sale.Id) : 0;
        PrintPage(Build(sale, copy, onlyNew), sale.TabNumber is { } t ? $"Comanda {t}" : $"Pedido #{sale.Number:000}");
        store.MarkKitchenPrinted(sale.Id);
    }

    private static Sale TestSale() => new()
    {
        Number = 12, Type = OrderType.Balcao, CreatedAt = DateTime.Now, CustomerName = "Maria",
        Items =
        [
            new SaleItem { Quantity = 1, ProductName = "Açaí no copo", Options = "500 ml · Granola, Banana · Nutella", Notes = "sem leite em pó" },
            new SaleItem { Quantity = 2, ProductName = "Pastel", Options = "Carne" },
        ]
    };

    public void PrintTest() => PrintPage(Build(TestSale(), 0), "Teste");

    /// <summary>O papel de exemplo, do tamanho real, para ver na tela.</summary>
    public FrameworkElement PreviewTest()
    {
        var content = Build(TestSale(), 0);
        var width = PaperMm * 96 / 25.4;
        return new Border { Width = width, Background = Brushes.White, Padding = new Thickness(4), Child = content };
    }

    /// <summary>Uma página só, da altura exata do conteúdo (a térmica não solta papel em branco).</summary>
    private void PrintPage(FrameworkElement content, string title)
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

            var width = PaperMm * 96 / 25.4;
            content.Width = width - 8;
            content.Measure(new Size(width - 8, double.PositiveInfinity));
            var height = Math.Ceiling(content.DesiredSize.Height) + 8;
            content.Arrange(new Rect(4, 4, width - 8, height - 8));
            var page = new FixedPage { Width = width, Height = height, Background = Brushes.White };
            FixedPage.SetLeft(content, 4);
            FixedPage.SetTop(content, 4);
            page.Children.Add(content);
            page.Measure(new Size(width, height));
            page.Arrange(new Rect(0, 0, width, height));
            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = new Size(width, height);
            doc.Pages.Add(new PageContent { Child = page });

            var dialog = new PrintDialog { PrintQueue = queue };
            dialog.PrintTicket.PageMediaSize = new PageMediaSize(width, height);
            dialog.PrintDocument(doc.DocumentPaginator, title);
        }
        catch (StoreException) { throw; }
        catch (Exception ex) { throw new StoreException("Não consegui imprimir: " + ex.Message); }
    }

    private FrameworkElement Build(Sale sale, int copy, IReadOnlyList<SaleItem>? onlyNew = null)
    {
        var items = onlyNew ?? sale.Items;
        var small = PaperMm == 58;
        var panel = new StackPanel { Background = Brushes.White };
        TextBlock T(string text, double size, FontWeight weight, TextAlignment align = TextAlignment.Left, double top = 0, double left = 0)
        {
            var t = new TextBlock
            {
                Text = text, FontSize = size, FontWeight = weight, TextAlignment = align, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(left, top, 0, 0), Foreground = Brushes.Black, FontFamily = new FontFamily("Segoe UI")
            };
            panel.Children.Add(t);
            return t;
        }

        T(store.StoreName.ToUpperInvariant(), small ? 10 : 11, FontWeights.Normal, TextAlignment.Center);
        if (onlyNew is not null) T("*** MAIS ITENS ***", small ? 11 : 12, FontWeights.Bold, TextAlignment.Center, 2);
        if (copy > 0) T($"*** {copy + 1}ª VIA ***", small ? 11 : 12, FontWeights.Bold, TextAlignment.Center, 2);
        T(sale.TabNumber is { } tab ? $"COMANDA {tab}" : $"PEDIDO #{sale.Number:000}", small ? 24 : 30, FontWeights.Black, TextAlignment.Center, 2);
        T($"{Labels.Of(sale.Type).ToUpperInvariant()}  ·  {DateTime.Now:HH:mm}", small ? 12 : 14, FontWeights.Bold, TextAlignment.Center);
        if (sale.TabNumber is not null) T($"Pedido #{sale.Number:000}", small ? 10 : 11, FontWeights.Normal, TextAlignment.Center);
        if (!string.IsNullOrWhiteSpace(sale.CustomerName))
        {
            // Nos pedidos do WhatsApp o nome vem com pagamento e endereço: endereço e pagamento só importam na entrega.
            var parts = sale.CustomerName.Split(" · ");
            var shown = sale.Type == OrderType.Delivery ? parts : parts.Where(p => !p.StartsWith("WhatsApp")).Take(1);
            foreach (var part in shown) T(part, small ? 11 : 13, FontWeights.SemiBold, TextAlignment.Center);
        }
        panel.Children.Add(Line());

        foreach (var item in items)
        {
            T($"{item.Quantity}x {item.ProductName}", small ? 13 : 16, FontWeights.Bold, top: 4);
            if (!string.IsNullOrWhiteSpace(item.Options))
                foreach (var group in item.Options.Split(" · "))
                    foreach (var choice in group.Split(", "))
                        T("+ " + choice, small ? 11 : 13, FontWeights.Normal, left: 10);
            if (!string.IsNullOrWhiteSpace(item.Notes)) T("OBS: " + item.Notes, small ? 11 : 13, FontWeights.Bold, top: 2, left: 10);
        }
        panel.Children.Add(Line());
        T($"{items.Sum(i => i.Quantity)} item(ns)", small ? 10 : 11, FontWeights.Normal, TextAlignment.Center);
        panel.Children.Add(new Border { Height = 16 }); // espaço para o corte
        return panel;
    }

    private static Border Line() => new()
    {
        BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 1.2), Margin = new Thickness(0, 6, 0, 2)
    };
}
