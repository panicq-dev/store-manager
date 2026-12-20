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
        ErrorText.Text = message;
        ErrorBox.Visibility = Visibility.Visible;
    }
}
