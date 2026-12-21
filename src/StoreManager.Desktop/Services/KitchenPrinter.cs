using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    /// <summary>Opção da lista para quem não tem impressora: o papel vira um PDF.</summary>
    public const string PdfChoice = "Salvar em PDF (sem impressora)";

    public static string PdfFolder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Vendaí", "Pedidos");

    public bool UsesPdf => string.IsNullOrWhiteSpace(PrinterName) || PrinterName == PdfChoice;

    public static List<string> Printers() => [PdfChoice, .. InstalledPrinters()];

    private static List<string> InstalledPrinters()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .Select(q => q.FullName).OrderBy(n => n).ToList();
        }
        catch (Exception first)
        {
            Log("lista (local+conexões)", first);
            try { using var server = new LocalPrintServer(); return server.GetPrintQueues().Select(q => q.FullName).OrderBy(n => n).ToList(); }
            catch (Exception second) { Log("lista (todas)", second); return []; }
        }
    }

    /// <summary>Guarda o erro em impressora-erros.txt na pasta de dados, para diagnosticar no PC do cliente.</summary>
    private static void Log(string where, Exception ex)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppPaths.Folder, "impressora-erros.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {where}: {ex}\n\n"); }
        catch (Exception) { }
    }

    /// <summary>
    /// Imprime o pedido. Com <paramref name="onlyNew"/>, imprime só os itens que acabaram de entrar na comanda
    /// (marcado "MAIS ITENS"), sem repetir o que a cozinha já recebeu. Só conta a via depois que imprimiu.
    /// </summary>
    /// <param name="open">No modo PDF, abre o arquivo na tela (desligado na impressão automática).</param>
    public void Print(Sale sale, IReadOnlyList<SaleItem>? onlyNew = null, bool open = true)
    {
        if (onlyNew is { Count: 0 }) return;
        var copy = onlyNew is null ? store.KitchenPrintCount(sale.Id) : 0;
        var name = $"{DateTime.Now:yyyy-MM-dd-HHmmss}-" + (sale.TabNumber is { } t ? $"comanda-{t}" : $"pedido-{sale.Number:000}");
        PrintPage(Build(sale, copy, onlyNew), sale.TabNumber is { } t2 ? $"Comanda {t2}" : $"Pedido #{sale.Number:000}", name, open);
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

    public void PrintTest() => PrintPage(Build(TestSale(), 0), "Teste", $"{DateTime.Now:yyyy-MM-dd-HHmmss}-teste", open: true);

    /// <summary>O papel de exemplo, do tamanho real, para ver na tela.</summary>
    public FrameworkElement PreviewTest()
    {
        var content = Build(TestSale(), 0);
        var width = PaperMm * 96 / 25.4;
        return new Border { Width = width, Background = Brushes.White, Padding = new Thickness(4), Child = content };
    }

    /// <summary>Uma página só, da altura exata do conteúdo (a térmica não solta papel em branco).</summary>
    private void PrintPage(FrameworkElement content, string title, string fileName, bool open)
    {
        if (UsesPdf)
        {
            SavePdf(content, fileName, open);
            return;
        }
        var name = PrinterName;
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
        catch (Exception ex) { Log("imprimir", ex); throw new StoreException("Não consegui imprimir: " + ex.Message); }
    }

    /// <summary>Sem impressora: desenha o papel e grava um PDF (uma página do tamanho do papel) em Documentos\\Vendaí\\Pedidos.</summary>
    private void SavePdf(FrameworkElement content, string fileName, bool open)
    {
        try
        {
            var width = PaperMm * 96 / 25.4;
            var paper = new Border { Width = width, Background = Brushes.White, Padding = new Thickness(4), Child = content };
            paper.Measure(new Size(width, double.PositiveInfinity));
            var height = Math.Ceiling(paper.DesiredSize.Height);
            paper.Arrange(new Rect(0, 0, width, height));
            paper.UpdateLayout();
            const double scale = 3; // nítido na tela e no papel
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(paper);
            var jpeg = new JpegBitmapEncoder { QualityLevel = 92 };
            jpeg.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Rgb24, null, 0)));
            using var image = new System.IO.MemoryStream();
            jpeg.Save(image);

            System.IO.Directory.CreateDirectory(PdfFolder);
            var path = System.IO.Path.Combine(PdfFolder, fileName + ".pdf");
            for (var n = 2; System.IO.File.Exists(path); n++) path = System.IO.Path.Combine(PdfFolder, $"{fileName}-{n}.pdf");
            System.IO.File.WriteAllBytes(path, Core.Services.SimplePdf.FromJpeg(image.ToArray(), bitmap.PixelWidth, bitmap.PixelHeight,
                width * 72 / 96, height * 72 / 96));
            if (open) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is not StoreException)
        {
            Log("pdf", ex);
            throw new StoreException($"Não consegui salvar o PDF do papel na pasta {PdfFolder}. Confira se a pasta Documentos existe e tem espaço.");
        }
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
