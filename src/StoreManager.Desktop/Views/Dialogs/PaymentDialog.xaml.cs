using System.Windows;
using StoreManager.Desktop.ViewModels;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views.Dialogs;

public partial class PaymentDialog : FluentWindow
{
    public PaymentViewModel ViewModel { get; }

    public PaymentDialog(PaymentViewModel vm)
    {
        InitializeComponent();
        DataContext = ViewModel = vm;
        Loaded += (_, _) =>
        {
            AmountBox.Focus();
            AmountBox.SelectAll();
        };
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.Validate()) return;
        DialogResult = true;
    }

    private void OnCopyPix(object sender, RoutedEventArgs e)
    {
        if (ViewModel.PixCode is { } code) Clipboard.SetText(code);
    }
}
