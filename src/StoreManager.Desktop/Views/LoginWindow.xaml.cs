using System.Windows;
using System.Windows.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views;

/// <summary>Entrar no sistema, ou criar a loja na primeira vez.</summary>
public partial class LoginWindow : FluentWindow
{
    private readonly StoreService _store;
    private readonly Prefs _prefs;
    private readonly ThemeService _theme;
    private readonly bool _setup;

    public User? User { get; private set; }

    public LoginWindow(StoreService store, Prefs prefs, ThemeService theme)
    {
        InitializeComponent();
        _store = store;
        _prefs = prefs;
        _theme = theme;
        _setup = !store.HasUsers();
        LoginPanel.Visibility = _setup ? Visibility.Collapsed : Visibility.Visible;
        SetupPanel.Visibility = _setup ? Visibility.Visible : Visibility.Collapsed;
        if (!_setup) BrandName.Text = store.StoreName;
        UserBox.Text = prefs.LastUser ?? string.Empty;
        UpdateThemeIcon();
        Loaded += (_, _) =>
        {
            if (_setup) StoreBox.Focus();
            else if (UserBox.Text.Length > 0) PasswordBox.Focus();
            else UserBox.Focus();
        };
    }

    private void UpdateThemeIcon() => ThemeIcon.Symbol = _theme.Icon;

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        _theme.Toggle();
        UpdateThemeIcon();
    }

    private void OnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (_setup) OnSetup(sender, e);
        else OnLogin(sender, e);
    }

    private void OnLogin(object sender, RoutedEventArgs e)
    {
        var user = _store.Login(UserBox.Text, PasswordBox.Password);
        if (user is null)
        {
            ShowError("Usuário ou senha errados. Confira e tente de novo.");
            PasswordBox.Clear();
            PasswordBox.Focus();
            return;
        }
        Finish(user);
    }

    // ---------- Criar conta ----------

    private void OnRegister(object sender, RoutedEventArgs e)
    {
        ErrorBox.Visibility = Visibility.Collapsed;
        LoginPanel.Visibility = Visibility.Collapsed;
        RegisterPanel.Visibility = Visibility.Visible;
        RegNameBox.Focus();
    }

    private void OnRegisterEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnCreateAccount(sender, e);
    }

    private void OnCreateAccount(object sender, RoutedEventArgs e)
    {
        try
        {
            var user = _store.SaveUser(null, RegNameBox.Text, RegUserBox.Text, RegPasswordBox.Password, isAdmin: false, active: true);
            Finish(user);
        }
        catch (StoreException ex) { ShowError(ex.Message); }
    }

    // ---------- Esqueci a senha ----------

    private void OnForgot(object sender, RoutedEventArgs e)
    {
        ErrorBox.Visibility = Visibility.Collapsed;
        LoginPanel.Visibility = Visibility.Collapsed;
        RecoverPanel.Visibility = Visibility.Visible;
        RecUserBox.Text = UserBox.Text;
        if (RecUserBox.Text.Length > 0) CodeBox.Focus(); else RecUserBox.Focus();
    }

    private void OnBackToLogin(object sender, RoutedEventArgs e)
    {
        ErrorBox.Visibility = Visibility.Collapsed;
        RecoverPanel.Visibility = Visibility.Collapsed;
        RegisterPanel.Visibility = Visibility.Collapsed;
        LoginPanel.Visibility = Visibility.Visible;
        PasswordBox.Focus();
    }

    private void OnMakeCode(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = PasswordRecovery.Create(_store, AppPaths.Folder, RecUserBox.Text, NoteFolder);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { /* sem programa para abrir .txt: o aviso abaixo diz onde está */ }
            ShowInfo($"O código está no arquivo \"{PasswordRecovery.FileName}\" na sua Área de Trabalho.");
            CodeBox.Focus();
        }
        catch (StoreException ex) { ShowError(ex.Message); }
    }

    /// <summary>
    /// O arquivo com o código vai para a Área de Trabalho: a pasta de dados pode estar redirecionada pelo
    /// Windows (app aberto por outro programa) e aí o Bloco de Notas não acha o arquivo.
    /// </summary>
    private static string NoteFolder => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) is { Length: > 0 } d ? d : AppPaths.Folder;

    private void ShowInfo(string message)
    {
        ErrorText.Text = message;
        ErrorBox.SetResourceReference(BackgroundProperty, "PrimarySoft");
        ErrorBox.SetResourceReference(BorderBrushProperty, "Primary");
        ErrorBox.Visibility = Visibility.Visible;
    }

    private void OnRecoverEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnReset(sender, e);
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        try
        {
            PasswordRecovery.Reset(_store, AppPaths.Folder, RecUserBox.Text, CodeBox.Text, RecPasswordBox.Password, NoteFolder);
            var user = _store.Login(RecUserBox.Text, RecPasswordBox.Password);
            if (user is not null) Finish(user);
        }
        catch (StoreException ex) { ShowError(ex.Message); }
    }

    private void OnSetup(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(StoreBox.Text))
        {
            ShowError("Digite o nome da loja.");
            return;
        }
        try
        {
            var user = _store.SaveUser(null, NameBox.Text, NewUserBox.Text, NewPasswordBox.Password, isAdmin: true, active: true);
            _store.StoreName = StoreBox.Text;
            if (DemoBox.IsChecked == true) DemoData.Seed(_store);
            Finish(user);
        }
        catch (StoreException ex)
        {
            ShowError(ex.Message);
        }
    }

    private void Finish(User user)
    {
        User = user;
        _prefs.LastUser = user.Username;
        _prefs.Save();
        DialogResult = true;
    }

    private void ShowError(string message)
    {
        ErrorBox.SetResourceReference(BackgroundProperty, "DangerSoft");
        ErrorBox.SetResourceReference(BorderBrushProperty, "Danger");
        ErrorText.Text = message;
        ErrorBox.Visibility = Visibility.Visible;
    }
}
