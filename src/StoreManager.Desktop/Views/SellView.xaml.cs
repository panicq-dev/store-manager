using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace StoreManager.Desktop.Views;

public partial class SellView : UserControl
{
    private Window? _window;

    public SellView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null) _window.PreviewKeyDown += OnKey;
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null) _window.PreviewKeyDown -= OnKey;
        };
    }

    // F2 vai direto para a busca
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F2) return;
        SearchBox.Focus();
        SearchBox.SelectAll();
        e.Handled = true;
    }
}
