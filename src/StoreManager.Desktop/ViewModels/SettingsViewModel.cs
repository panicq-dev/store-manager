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
    public string Subtitle => IsAdmin
        ? "Nome da loja, maquininha e Pix, usuários e cópia de segurança. O modo escuro fica no botão da lua."
        : "Aparência do sistema. O resto quem mexe é o administrador.";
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
            Dialogs.Info("Teste enviado", main.Printer.UsesPdf
                ? $"PDF salvo em {KitchenPrinter.PdfFolder}."
                : "Confira o papel na impressora. Se saiu cortado dos lados, troque a largura do papel.");
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    private void LoadWhatsAppSummary()
    {
        var wa = main.WhatsApp;
        WhatsAppSummary = !wa.Connected
            ? "Desligado. O cliente pede pela conversa e o pedido aparece aqui com som."
            : wa.Problem is { } p ? $"Número {wa.Number} · Problema: {p}"
            : $"Número {wa.Number} · {(wa.Open ? "recebendo pedidos" : "loja fechada no robô")} · {(wa.Delivery ? $"entrega {wa.Fee:C}" : "só retirada")}";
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
    [ObservableProperty] private string _userFormTitle = "Novo usuário";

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

    partial void OnSelectedUserChanged(User? value)
    {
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
            Core.Services.Payments.PixProviderKind.MercadoPago => "Pix na tela pelo Mercado Pago",
            Core.Services.Payments.PixProviderKind.PagBank => "Pix na tela pelo PagBank",
            _ => "Pix sem integração"
        };
        var card = p.Card == Core.Services.Payments.CardProviderKind.MercadoPago
            ? "cartão vai sozinho para a maquininha Point"
            : "cartão digitado na maquininha";
        PaymentSummary = $"{pix} · {card}";
    }

    [ObservableProperty] private string _licenseSummary = string.Empty;
    public string MachineCode => LicenseService.MachineCode;
    public bool LicenseEnabled => LicenseService.Enabled;

    private void LoadLicense()
    {
        var info = new LicenseService(store).Current();
        LicenseSummary = !LicenseService.Enabled ? "Versão de desenvolvimento: sem licença."
            : info.Ok ? $"Ativa até {info.Expires:dd/MM/yyyy}" + (info.Customer is { Length: > 0 } c ? $" · {c}" : "")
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
        Dialogs.Info("Pronto!", $"Código ativado. {LicenseSummary}.");
    }

    [RelayCommand]
    private void ConfigurePayments()
    {
        if (new Views.Dialogs.PaymentSettingsDialog(main.Payments).ShowDialog() == true)
        {
            LoadPaymentSummary();
            Dialogs.Info("Pronto!", "Pagamentos configurados. Faça uma venda de teste para conferir.");
        }
    }

    [RelayCommand]
    private void SaveStore()
    {
        if (string.IsNullOrWhiteSpace(StoreName)) { Dialogs.Error("Digite o nome da loja."); return; }
        store.StoreName = StoreName;
        main.StoreName = store.StoreName;
        Dialogs.Info("Pronto!", "O nome da loja foi salvo.");
    }

    [RelayCommand]
    private void NewUser()
    {
        SelectedUser = null;
        UserFormTitle = "Novo usuário";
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
            Dialogs.Info("Pronto!", $"Usuário {UserName} salvo.");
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
        Dialogs.Info("Cópia salva!", $"Guarde este arquivo em um pendrive ou na nuvem:\n{dialog.FileName}");
    }
}
