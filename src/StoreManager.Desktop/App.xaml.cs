using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Threading;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.ViewModels;
using StoreManager.Desktop.Views;
using StoreManager.Desktop.Views.Dialogs;

namespace StoreManager.Desktop;

public partial class App : Application
{
    private StoreService _store = null!;
    private ThemeService _theme = null!;
    private Prefs _prefs = null!;
    private LicenseService _license = null!;
    private readonly DispatcherTimer _licenseTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    private MainViewModel? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var culture = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;
        var language = XmlLanguage.GetLanguage(culture.IetfLanguageTag);
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(language));
        FrameworkContentElement.LanguageProperty.OverrideMetadata(typeof(TextElement), new FrameworkPropertyMetadata(language));

        DispatcherUnhandledException += OnUnhandledException;

        _prefs = Prefs.Load();
        _theme = new ThemeService(_prefs);
        _theme.Apply();

        _store = new StoreService(AppPaths.Database, AppPaths.Photos);
        try
        {
            _store.Initialize();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Não consegui abrir o banco da loja em {AppPaths.Database}.\n\n{ex.Message}", AppInfo.Name,
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _license = new LicenseService(_store);
        if (!EnsureLicense())
        {
            Shutdown();
            return;
        }
        _licenseTimer.Tick += (_, _) => CheckLicenseWhileOpen();
        _licenseTimer.Start();

        ShowLogin();
    }

    /// <summary>Sem licença válida o sistema não abre: só a tela de ativação.</summary>
    private bool EnsureLicense()
    {
        var info = _license.Current();
        if (!info.Ok)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (new ActivationWindow(_license, info).ShowDialog() != true) return false;
            info = _license.Current();
        }
        _license.Touch();
        if (_main is not null) _main.LicenseNotice = Notice(info);
        return true;
    }

    public static string? LicenseNotice(LicenseInfo info) => Notice(info);

    private static string? Notice(LicenseInfo info) => !info.EndingSoon ? null : info.DaysLeft == 0
        ? "A mensalidade vence hoje. Sem o código novo, o Vendaí trava amanhã."
        : $"A mensalidade vence {(info.DaysLeft == 1 ? "amanhã" : $"em {info.DaysLeft} dias")}, {info.Expires:dd/MM}. Peça o código novo para o Vendaí não travar.";

    /// <summary>Com o sistema aberto: se a mensalidade vencer, fecha tudo e pede a ativação.</summary>
    private void CheckLicenseWhileOpen()
    {
        // Só com o sistema aberto e sem nenhuma janela por cima (ex.: pagamento em andamento).
        if (_main is null || Windows.Count > 1) return;
        var info = _license.Current();
        if (info.Ok)
        {
            _license.Touch();
            if (_main is not null) _main.LicenseNotice = Notice(info);
            return;
        }
        _licenseTimer.Stop();
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        foreach (var w in Windows.OfType<Window>().ToList()) w.Close();
        _main = null;
        if (!EnsureLicense())
        {
            Shutdown();
            return;
        }
        _licenseTimer.Start();
        ShowLogin();
    }

    private void ShowLogin()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var login = new LoginWindow(_store, _prefs, _theme);
        if (login.ShowDialog() != true || login.User is null)
        {
            Shutdown();
            return;
        }

        var session = new Session { User = login.User };
        var vm = new MainViewModel(_store, session, _theme);
        vm.LicenseNotice = Notice(_license.Current());
        _main = vm;
        var main = new MainWindow(vm);
        vm.LogoutRequested += () =>
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            main.Close();
            ShowLogin();
        };
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (e.Exception is StoreException se) Dialogs.Error(se.Message);
        else MessageBox.Show(e.Exception.ToString(), "Erro inesperado", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
