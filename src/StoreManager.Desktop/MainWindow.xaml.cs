using StoreManager.Desktop.ViewModels;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop;

public partial class MainWindow : FluentWindow
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.Initialize();
    }
}
