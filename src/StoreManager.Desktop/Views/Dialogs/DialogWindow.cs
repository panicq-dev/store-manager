using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Base das janelas de diálogo: sem borda do Windows, cartão arredondado com sombra, Esc fecha.</summary>
public class DialogWindow : Window
{
    public DialogWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontSize = 14;
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
        if (Owner == this || Owner?.IsVisible != true) { Owner = null; WindowStartupLocation = WindowStartupLocation.CenterScreen; }
        Language = System.Windows.Markup.XmlLanguage.GetLanguage("pt-BR");
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; }
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
    }
}
