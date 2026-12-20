using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Threading;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.ViewModels;
using StoreManager.Desktop.Views;

namespace StoreManager.Desktop;

public partial class App : Application
{
    private StoreService _store = null!;
    private ThemeService _theme = null!;
    private Prefs _prefs = null!;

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
            MessageBox.Show($"Não consegui abrir o banco da loja em {AppPaths.Database}.\n\n{ex.Message}", "Store Manager",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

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
