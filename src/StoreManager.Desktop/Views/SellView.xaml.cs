using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using StoreManager.Desktop.Controls;
using StoreManager.Desktop.ViewModels;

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

    // Uma bolinha sai do produto e cai no pedido. Produto com montagem abre a janela, então não voa.
    private void OnProductClick(object sender, RoutedEventArgs e)
    {
        if (!Motion.Enabled || sender is not FrameworkElement { DataContext: ProductCard { HasOptions: false } } card) return;
        const double size = 26;
        var from = card.TranslatePoint(new Point(card.ActualWidth / 2, card.ActualHeight / 2), FlyLayer);
        var to = CartIcon.TranslatePoint(new Point(CartIcon.ActualWidth / 2, CartIcon.ActualHeight / 2), FlyLayer);
        var dot = new Ellipse { Width = size, Height = size };
        dot.SetResourceReference(Shape.FillProperty, "Primary");
        FlyLayer.Children.Add(dot);
        var x = Motion.To(to.X - size / 2, 420, from.X - size / 2);
        x.Completed += (_, _) =>
        {
            FlyLayer.Children.Remove(dot);
            Motion.Pop(CartIcon);
        };
        dot.BeginAnimation(Canvas.LeftProperty, x);
        dot.BeginAnimation(Canvas.TopProperty, Motion.To(to.Y - size / 2, 420, from.Y - size / 2, spring: true));
    }
}
