using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class SettingsViewModel(StoreService store, Session session, ThemeService theme, MainViewModel main)
    : ObservableObject, IPage
{
    public ThemeService Theme => theme;
    public bool IsAdmin => session.IsAdmin;
    public string DataFolder => AppPaths.Folder;

    public ObservableCollection<User> Users { get; } = [];

    [ObservableProperty] private string _storeName = string.Empty;
    [ObservableProperty] private string _paymentSummary = string.Empty;
    [ObservableProperty] private string _whatsAppSummary = string.Empty;

    // ---------- Impressora da cozinha ----------
    public ObservableCollection<string> Printers { get; } = [];

    public string? PrinterName
    {
        get => main.Printer.PrinterName is { Length: > 0 } n ? n : KitchenPrinter.PdfChoice;
        set
        {
            if (_loadingPrinters || value is null) return; // recarregar a lista não pode apagar a escolha salva
            main.Printer.PrinterName = value;
            OnPropertyChanged();
        }
    }

    public bool Paper58 { get => main.Printer.PaperMm == 58; set { if (value) { main.Printer.PaperMm = 58; OnPropertyChanged(nameof(Paper80)); } } }
    public bool Paper80 { get => main.Printer.PaperMm == 80; set { if (value) { main.Printer.PaperMm = 80; OnPropertyChanged(nameof(Paper58)); } } }
    public bool AutoPrint { get => main.Printer.AutoPrint; set => main.Printer.AutoPrint = value; }

    private bool _loadingPrinters;

    private void LoadPrinters()
    {
        _loadingPrinters = true;
        try
        {
            Printers.Clear();
            foreach (var p in KitchenPrinter.Printers()) Printers.Add(p);
            if (PrinterName is { } current && !Printers.Contains(current)) Printers.Add(current);
        }
        finally { _loadingPrinters = false; }
        OnPropertyChanged(nameof(PrinterName));
    }

    /// <summary>Mostra na tela como o papel sai, sem precisar de impressora.</summary>
    [RelayCommand]
    private void PreviewTicket() => new Views.Dialogs.TicketPreviewDialog(main.Printer.PreviewTest()).ShowDialog();

    [RelayCommand]
    private void RefreshPrinters() => LoadPrinters();

    [RelayCommand]
    private void TestPrint()
    {
        try
        {
            main.Printer.PrintTest();
            Dialogs.Info("Teste feito", main.Printer.UsesPdf
                ? $"O PDF está em {KitchenPrinter.PdfFolder}."
                : "Veja se o papel saiu direito. Se cortou dos lados, troque a largura.");
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    private void LoadWhatsAppSummary()
    {
        var wa = main.WhatsApp;
        WhatsAppSummary = !wa.Connected
            ? wa.Problem ?? "Desligado. Quando ligar, o cliente pede pela conversa e o Vendaí toca um som aqui."
            : wa.Problem is { } p ? $"Número {wa.Number} com problema: {p}"
            : $"{(wa.Open ? "Recebendo pedidos" : "Fechado para pedidos")} no {wa.Number}, {(wa.Delivery ? $"com entrega a {wa.Fee:C}" : "só para retirada")}.";
    }

    [RelayCommand]
    private void ConfigureWhatsApp()
    {
        new Views.Dialogs.WhatsAppSettingsDialog(main.WhatsApp).ShowDialog();
        LoadWhatsAppSummary();
    }

    // Formulário de usuário
    [ObservableProperty] private User? _selectedUser;
    [ObservableProperty] private string _userName = string.Empty;
    [ObservableProperty] private string _userLogin = string.Empty;
    [ObservableProperty] private string _userPassword = string.Empty;
    [ObservableProperty] private bool _userIsAdmin;
    [ObservableProperty] private bool _userActive = true;
    [ObservableProperty] private string _userFormTitle = "Nova pessoa";

    public void Load()
    {
        LoadPrinters();
        StoreName = store.StoreName;
        LoadPaymentSummary();
        LoadWhatsAppSummary();
        LoadLicense();
        Users.Clear();
        if (IsAdmin) foreach (var u in store.GetUsers()) Users.Add(u);
        NewUser();
    }

    public string PasswordHint => SelectedUser is null ? "Pelo menos 4 caracteres" : "Em branco, continua a mesma";

    partial void OnSelectedUserChanged(User? value)
    {
        OnPropertyChanged(nameof(PasswordHint));
        if (value is null) return;
        UserFormTitle = $"Editar {value.Name}";
        UserName = value.Name;
        UserLogin = value.Username;
        UserPassword = string.Empty;
        UserIsAdmin = value.IsAdmin;
        UserActive = value.Active;
    }

    private void LoadPaymentSummary()
    {
        var p = main.Payments.Load();
        var pix = p.Pix switch
        {
            Core.Services.Payments.PixProviderKind.MercadoPago => "Pix com QR Code pelo Mercado Pago",
            Core.Services.Payments.PixProviderKind.PagBank => "Pix com QR Code pelo PagBank",
            _ => "Pix pela chave da loja"
        };
        var card = p.Card == Core.Services.Payments.CardProviderKind.MercadoPago
            ? "o valor do cartão vai sozinho para a maquininha"
            : "o cartão você digita na maquininha";
        PaymentSummary = $"{pix}; {card}.";
    }

    [ObservableProperty] private string _licenseSummary = string.Empty;
    public string MachineCode => LicenseService.MachineCode;
    public bool LicenseEnabled => LicenseService.Enabled;

    private void LoadLicense()
    {
        var info = new LicenseService(store).Current();
        LicenseSummary = !LicenseService.Enabled ? "Versão de desenvolvimento, sem licença."
            : info.Ok ? $"Ativa até {info.Expires:dd/MM/yyyy}" + (info.Customer is { Length: > 0 } c ? $" para {c}" : "")
            : Core.Services.License.Explain(info);
    }

    /// <summary>Colar o código novo da mensalidade antes de vencer.</summary>
    [RelayCommand]
    private void ChangeLicense()
    {
        var license = new LicenseService(store);
        if (new Views.Dialogs.ActivationWindow(license, license.Current(), renewing: true).ShowDialog() != true) return;
        LoadLicense();
        main.LicenseNotice = App.LicenseNotice(license.Current());
        Dialogs.Info("Licença renovada", $"{LicenseSummary}.");
    }

    [RelayCommand]
    private void ConfigurePayments()
    {
        if (new Views.Dialogs.PaymentSettingsDialog(main.Payments).ShowDialog() == true)
        {
            LoadPaymentSummary();
            Dialogs.Info("Pagamentos salvos", "Faça uma venda de valor baixo para conferir se está tudo certo.");
        }
    }

    [RelayCommand]
    private void SaveStore()
    {
        if (string.IsNullOrWhiteSpace(StoreName)) { Dialogs.Error("A loja precisa de um nome."); return; }
        store.StoreName = StoreName;
        main.StoreName = store.StoreName;
        Dialogs.Info("Nome salvo", $"Agora a loja se chama {store.StoreName}.");
    }

    [RelayCommand]
    private void NewUser()
    {
        SelectedUser = null;
        UserFormTitle = "Nova pessoa";
        UserName = UserLogin = UserPassword = string.Empty;
        UserIsAdmin = false;
        UserActive = true;
    }

    [RelayCommand]
    private void SaveUser()
    {
        try
        {
            store.SaveUser(SelectedUser?.Id, UserName, UserLogin, UserPassword, UserIsAdmin, UserActive);
            Dialogs.Info("Salvo", $"Os dados de {UserName} foram guardados.");
            Load();
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private void OpenDataFolder() => Process.Start(new ProcessStartInfo(AppPaths.Folder) { UseShellExecute = true });

    [RelayCommand]
    private void Backup()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Onde salvar a cópia de segurança?",
            FileName = $"loja-backup-{DateTime.Now:yyyy-MM-dd}.db",
            Filter = "Cópia da loja (*.db)|*.db"
        };
        if (dialog.ShowDialog() != true) return;
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Copy(AppPaths.Database, dialog.FileName, overwrite: true);
        Dialogs.Info("Cópia feita", $"Ela está em {dialog.FileName}.\n\nSe puder, leve para um pendrive ou para a nuvem.");
    }
}
