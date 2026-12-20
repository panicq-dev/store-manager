using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.ViewModels;
using StoreManager.Desktop.Views;

namespace StoreManager.Desktop;

public partial class App : Application
{
    private IHost? _host;

    public static IServiceProvider Services => ((App)Current)._host!.Services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var culture = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;
        var language = XmlLanguage.GetLanguage(culture.IetfLanguageTag);
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(language));
        // Os <Run> são FrameworkContentElement: sem isto mostram "$" em vez de "R$".
        FrameworkContentElement.LanguageProperty.OverrideMetadata(typeof(System.Windows.Documents.TextElement), new FrameworkPropertyMetadata(language));

        DispatcherUnhandledException += OnUnhandledException;

        _host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton<LocalSettingsStore>();
                services.AddSingleton<ThemeService>();
                services.AddSingleton<SessionService>();
                services.AddSingleton<LocalCache>();
                services.AddSingleton(new System.Net.Http.HttpClient(new System.Net.Http.SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
                }));
                services.AddSingleton<ApiClient>();
                services.AddSingleton<SyncService>();
                services.AddSingleton<PrinterService>();
                services.AddSingleton<UpdateService>();
                services.AddSingleton<IDialogService, DialogService>();

                services.AddSingleton<MainViewModel>();
                services.AddTransient<LoginViewModel>();
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<PosViewModel>();
                services.AddTransient<KitchenViewModel>();
                services.AddTransient<CashViewModel>();
                services.AddTransient<ProductsViewModel>();
                services.AddTransient<StockViewModel>();
                services.AddTransient<CustomersViewModel>();
                services.AddTransient<FinancialViewModel>();
                services.AddTransient<ReportsViewModel>();
                services.AddTransient<UsersViewModel>();
                services.AddTransient<SettingsViewModel>();
            })
            .Build();

        Services.GetRequiredService<ThemeService>().Apply();
        ShowLogin();
    }

    /// <summary>Mostra o login. Se entrar, abre a janela principal; se fechar, encerra o app.</summary>
    public void ShowLogin()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var login = new LoginWindow(Services.GetRequiredService<LoginViewModel>(), Services.GetRequiredService<ThemeService>());
        if (login.ShowDialog() != true)
        {
            Shutdown();
            return;
        }

        var main = new MainWindow(Services.GetRequiredService<MainViewModel>());
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Erro inesperado", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
