using System.Windows;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.ViewModels;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views.Dialogs;

public partial class NewOrderDialog : FluentWindow
{
    public NewOrderViewModel ViewModel { get; }
    public OrderCreateRequest? Result { get; private set; }

    public NewOrderDialog(NewOrderViewModel vm)
    {
        InitializeComponent();
        DataContext = ViewModel = vm;
    }

    private async void OnConfirm(object sender, RoutedEventArgs e)
    {
        try
        {
            Result = await ViewModel.BuildAsync();
            if (Result is not null) DialogResult = true;
        }
        catch (Exception ex) when (ex is ApiException or OfflineException)
        {
            ViewModel.Error = ex.Message;
        }
    }
}
