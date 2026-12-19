using System.IO;
using System.Text.Json;
using StoreManager.Printing;

namespace StoreManager.Desktop.Services;

/// <summary>Configurações deste computador (não vão para o banco): endereço da API e impressoras.</summary>
public sealed class LocalSettings
{
    public string ApiBaseUrl { get; set; } = "http://localhost:5080";
    public string TerminalName { get; set; } = Environment.MachineName;
    public string? LastUsername { get; set; }

    /// <summary>Impressora do cupom: nome da impressora no Windows ou "ip:porta" para impressora de rede.</summary>
    public string? ReceiptPrinter { get; set; }
    /// <summary>Impressora da cozinha (opcional). Vazio usa a do cupom.</summary>
    public string? KitchenPrinter { get; set; }
    public int PaperColumns { get; set; } = 48;
    public PrinterCodePage CodePage { get; set; } = PrinterCodePage.Cp850;
    public bool AutoPrintKitchen { get; set; } = true;
    public bool AutoPrintReceipt { get; set; } = true;
    public bool OpenDrawerOnCash { get; set; } = true;
    public bool DarkTheme { get; set; }
    /// <summary>Canal de atualização (GitHub Releases do repositório).</summary>
    public string UpdateUrl { get; set; } = "https://github.com/panicq-dev/store-manager";

    public PrinterProfile PrinterProfile => new(PaperColumns, CodePage, OpenDrawerOnCash);
}

public sealed class LocalSettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StoreManager");

    private static string FilePath => Path.Combine(DataFolder, "settings.json");

    public LocalSettings Current { get; private set; } = Load();

    private static LocalSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<LocalSettings>(File.ReadAllText(FilePath)) ?? new LocalSettings();
        }
        catch
        {
            // arquivo corrompido: volta ao padrão
        }
        return new LocalSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Json));
    }
}
