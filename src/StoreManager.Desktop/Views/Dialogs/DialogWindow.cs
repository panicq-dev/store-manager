using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using StoreManager.Desktop.Controls;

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
        // A primeira janela do app (ex.: ativação) vira a MainWindow: não pode ser dona dela mesma.
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w != this) ?? Application.Current.MainWindow;
        if (owner is not null && owner != this && owner.IsVisible) Owner = owner;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Language = System.Windows.Markup.XmlLanguage.GetLanguage("pt-BR");
        Loaded += (_, _) => { if (Content is FrameworkElement card) Motion.Rise(card, 0); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; }
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
    }
}
