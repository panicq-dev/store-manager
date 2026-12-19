using System.ComponentModel;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using StoreManager.Contracts;
using StoreManager.Domain.Enums;
using StoreManager.Printing;

namespace StoreManager.Desktop.Services;

/// <summary>Envia ESC/POS direto para a impressora (driver "Generic / Text Only" ou da fabricante),
/// ou por rede no formato "192.168.0.50:9100".</summary>
public sealed class PrinterService(LocalSettingsStore settings, SessionService session)
{
    private LocalSettings S => settings.Current;

    private StoreSettingsDto Store => session.Store ?? new StoreSettingsDto("Minha Loja", null, null, null, null, null, null, null, null, null, 0, 0, 0);

    public bool HasReceiptPrinter => !string.IsNullOrWhiteSpace(S.ReceiptPrinter);

    public Task PrintReceiptAsync(OrderDto order, string? pixPayload = null) =>
        SendAsync(S.ReceiptPrinter, ReceiptRenderer.CustomerReceipt(order, Store, S.PrinterProfile, pixPayload), "Cupom");

    public async Task PrintKitchenAsync(OrderDto order, IEnumerable<OrderItemDto>? onlyItems = null)
    {
        var items = (onlyItems ?? order.Items)
            .Where(i => i.Status != OrderItemStatus.Cancelado && i.PrintSector != PrintSector.Nenhum).ToList();
        foreach (var group in items.GroupBy(i => i.PrintSector))
        {
            var sector = group.Key == PrintSector.Bar ? "Bar" : "Cozinha";
            var printer = string.IsNullOrWhiteSpace(S.KitchenPrinter) ? S.ReceiptPrinter : S.KitchenPrinter;
            await SendAsync(printer, ReceiptRenderer.KitchenTicket(order, group, sector, S.PrinterProfile), $"Pedido {order.Number}");
        }
    }

    public Task PrintCashReportAsync(CashSessionDto session) =>
        SendAsync(S.ReceiptPrinter, ReceiptRenderer.CashReport(session, Store, S.PrinterProfile), "Caixa");

    public Task OpenDrawerAsync() =>
        SendAsync(S.ReceiptPrinter, new EscPosBuilder(S.PaperColumns, S.CodePage).OpenDrawer().ToArray(), "Gaveta");

    public Task TestAsync(string? printer) =>
        SendAsync(printer, new EscPosBuilder(S.PaperColumns, S.CodePage)
            .Align(Align.Center).Bold().Line("TESTE DE IMPRESSÃO").Bold(false)
            .Line(Store.StoreName).Line("Acentuação: ç ã õ é ê í ó ú").Separator().Line(DateTime.Now.ToString("dd/MM/yyyy HH:mm"))
            .Cut().ToArray(), "Teste");

    public static IReadOnlyList<string> InstalledPrinters()
    {
        try
        {
            using var server = new System.Printing.LocalPrintServer();
            return server.GetPrintQueues([System.Printing.EnumeratedPrintQueueTypes.Local, System.Printing.EnumeratedPrintQueueTypes.Connections])
                .Select(q => q.FullName).OrderBy(n => n).ToList();
        }
        catch
        {
            return [];
        }
    }

    private static Task SendAsync(string? printer, byte[] data, string docName)
    {
        if (string.IsNullOrWhiteSpace(printer))
            throw new InvalidOperationException("Nenhuma impressora configurada. Ajuste em Configurações.");
        return Task.Run(() =>
        {
            if (TryParseNetwork(printer, out var host, out var port))
            {
                using var client = new TcpClient();
                client.Connect(host, port);
                using var stream = client.GetStream();
                stream.Write(data);
                stream.Flush();
            }
            else
            {
                RawPrinter.Send(printer, data, docName);
            }
        });
    }

    private static bool TryParseNetwork(string value, out string host, out int port)
    {
        host = string.Empty;
        port = 9100;
        var parts = value.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out port)) return false;
        host = parts[0];
        return System.Net.IPAddress.TryParse(host, out _) || host.Contains('.');
    }
}

/// <summary>Impressão RAW pelo spooler do Windows (winspool.drv).</summary>
internal static class RawPrinter
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string pDocName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pOutputFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string pDataType;
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(string printerName, out IntPtr handle, IntPtr defaults);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr handle);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int StartDocPrinter(IntPtr handle, int level, ref DocInfo docInfo);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr handle, byte[] bytes, int count, out int written);

    public static void Send(string printerName, byte[] data, string docName)
    {
        if (!OpenPrinter(printerName, out var handle, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Não foi possível abrir a impressora \"{printerName}\".");
        try
        {
            var doc = new DocInfo { pDocName = docName, pDataType = "RAW" };
            if (StartDocPrinter(handle, 1, ref doc) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                StartPagePrinter(handle);
                if (!WritePrinter(handle, data, data.Length, out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                EndPagePrinter(handle);
            }
            finally
            {
                EndDocPrinter(handle);
            }
        }
        finally
        {
            ClosePrinter(handle);
        }
    }
}
