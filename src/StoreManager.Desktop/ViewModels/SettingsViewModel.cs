using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Printing;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Dados da loja (no servidor) e configurações deste computador (API, impressoras, tema).</summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly ApiClient _api;
    private readonly LocalSettingsStore _local;
    private readonly SessionService _session;
    private readonly PrinterService _printer;

    public SettingsViewModel(ApiClient api, LocalSettingsStore local, SessionService session, PrinterService printer, IDialogService dialogs)
        : base(dialogs)
    {
        _api = api;
        _local = local;
        _session = session;
        _printer = printer;
        var s = local.Current;
        _apiBaseUrl = s.ApiBaseUrl;
        _receiptPrinter = s.ReceiptPrinter;
        _kitchenPrinter = s.KitchenPrinter;
        _paperColumns = s.PaperColumns;
        _codePage = CodePages.First(c => c.Value == s.CodePage);
        _autoPrintKitchen = s.AutoPrintKitchen;
        _autoPrintReceipt = s.AutoPrintReceipt;
        _openDrawerOnCash = s.OpenDrawerOnCash;
        _darkTheme = s.DarkTheme;
    }

    public override string Title => "Configurações";
    public bool IsManager => _session.IsManager;

    public ObservableCollection<string> Printers { get; } = [];
    public IReadOnlyList<Option<int>> PaperSizes { get; } = [new(48, "80 mm (48 colunas)"), new(42, "80 mm fonte B (42 colunas)"), new(32, "58 mm (32 colunas)")];
    public IReadOnlyList<Option<PrinterCodePage>> CodePages { get; } =
        [new(PrinterCodePage.Cp850, "PC850 Multilíngue (padrão)"), new(PrinterCodePage.Cp860, "PC860 Português")];

    // Loja
    [ObservableProperty] private string _storeName = string.Empty;
    [ObservableProperty] private string? _legalName;
    [ObservableProperty] private string? _document;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _address;
    [ObservableProperty] private string? _city;
    [ObservableProperty] private string? _receiptFooter;
    [ObservableProperty] private string? _pixKey;
    [ObservableProperty] private string? _pixMerchantName;
    [ObservableProperty] private string? _pixMerchantCity;
    [ObservableProperty] private decimal _serviceFeePercent;
    [ObservableProperty] private decimal _defaultDeliveryFee;
    [ObservableProperty] private decimal _loyaltyPointsPerReal;

    // Este computador
    [ObservableProperty] private string _apiBaseUrl;
    [ObservableProperty] private string? _receiptPrinter;
    [ObservableProperty] private string? _kitchenPrinter;
    [ObservableProperty] private int _paperColumns;
    [ObservableProperty] private Option<PrinterCodePage> _codePage;
    [ObservableProperty] private bool _autoPrintKitchen;
    [ObservableProperty] private bool _autoPrintReceipt;
    [ObservableProperty] private bool _openDrawerOnCash;
    [ObservableProperty] private bool _darkTheme;

    public Option<int>? SelectedPaper
    {
        get => PaperSizes.FirstOrDefault(p => p.Value == PaperColumns);
        set
        {
            if (value is null) return;
            PaperColumns = value.Value;
            OnPropertyChanged();
        }
    }

    partial void OnDarkThemeChanged(bool value) => ThemeHelper.Apply(value);

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Printers.Clear();
        foreach (var p in PrinterService.InstalledPrinters()) Printers.Add(p);
        var s = await _api.GetAsync<StoreSettingsDto>("/api/settings");
        StoreName = s.StoreName;
        LegalName = s.LegalName;
        Document = s.Document;
        Phone = s.Phone;
        Address = s.Address;
        City = s.City;
        ReceiptFooter = s.ReceiptFooter;
        PixKey = s.PixKey;
        PixMerchantName = s.PixMerchantName;
        PixMerchantCity = s.PixMerchantCity;
        ServiceFeePercent = s.ServiceFeePercent;
        DefaultDeliveryFee = s.DefaultDeliveryFee;
        LoyaltyPointsPerReal = s.LoyaltyPointsPerReal;
    });

    [RelayCommand]
    private Task SaveStoreAsync() => RunAsync(async () =>
    {
        _session.Store = await _api.PutAsync<StoreSettingsDto>("/api/settings", new StoreSettingsDto(
            StoreName, LegalName, Document, Phone, Address, City, ReceiptFooter, PixKey, PixMerchantName, PixMerchantCity,
            ServiceFeePercent, DefaultDeliveryFee, LoyaltyPointsPerReal));
    }, "Dados da loja salvos.");

    [RelayCommand]
    private async Task SeedDemoAsync()
    {
        if (!Dialogs.Confirm("Criar um cardápio de exemplo de açaiteria e pastelaria (produtos, complementos e insumos)? Só funciona com o cardápio vazio.")) return;
        await RunAsync(() => _api.PostAsync<object>("/api/setup/demo"), "Cardápio de exemplo criado. Veja em Cardápio e Estoque.");
    }

    [RelayCommand]
    private void SaveLocal()
    {
        var s = _local.Current;
        s.ApiBaseUrl = ApiBaseUrl.Trim();
        s.ReceiptPrinter = string.IsNullOrWhiteSpace(ReceiptPrinter) ? null : ReceiptPrinter.Trim();
        s.KitchenPrinter = string.IsNullOrWhiteSpace(KitchenPrinter) ? null : KitchenPrinter.Trim();
        s.PaperColumns = PaperColumns;
        s.CodePage = CodePage.Value;
        s.AutoPrintKitchen = AutoPrintKitchen;
        s.AutoPrintReceipt = AutoPrintReceipt;
        s.OpenDrawerOnCash = OpenDrawerOnCash;
        s.DarkTheme = DarkTheme;
        _local.Save();
        StatusMessage = "Configurações deste computador salvas.";
    }

    [RelayCommand]
    private Task TestReceiptAsync()
    {
        SaveLocal();
        return RunAsync(() => _printer.TestAsync(ReceiptPrinter), "Teste enviado para a impressora do cupom.");
    }

    [RelayCommand]
    private Task TestKitchenAsync()
    {
        SaveLocal();
        return RunAsync(() => _printer.TestAsync(string.IsNullOrWhiteSpace(KitchenPrinter) ? ReceiptPrinter : KitchenPrinter), "Teste enviado para a impressora da cozinha.");
    }
}
