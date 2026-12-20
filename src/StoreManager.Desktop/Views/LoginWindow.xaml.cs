using System.Windows;
using System.Windows.Input;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.ViewModels;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views;

public partial class LoginWindow : FluentWindow
{
    private readonly LoginViewModel _vm;

    public LoginWindow(LoginViewModel vm, ThemeService theme)
    {
        InitializeComponent();
        ThemeButton.DataContext = theme;
        DataContext = _vm = vm;
        vm.LoggedIn += () =>
        {
            DialogResult = true;
            Close();
        };
        Loaded += async (_, _) =>
        {
            if (string.IsNullOrEmpty(vm.Username)) UserBox.Focus();
            else PasswordBox.Focus();
            await vm.InitializeAsync();
        };
    }

    private async void OnLoginClick(object sender, RoutedEventArgs e) => await _vm.LoginAsync(PasswordBox.Password);

    private async void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await _vm.LoginAsync(PasswordBox.Password);
    }

    private void OnToggleServer(object sender, RoutedEventArgs e) => _vm.ShowServer = !_vm.ShowServer;
}
