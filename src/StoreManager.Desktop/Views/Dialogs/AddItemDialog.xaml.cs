using System.Windows;
using StoreManager.Desktop.ViewModels;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views.Dialogs;

public partial class AddItemDialog : FluentWindow
{
    public AddItemViewModel ViewModel { get; }

    public AddItemDialog(AddItemViewModel vm)
    {
        InitializeComponent();
        DataContext = ViewModel = vm;
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.Validate()) return;
        DialogResult = true;
    }
}
