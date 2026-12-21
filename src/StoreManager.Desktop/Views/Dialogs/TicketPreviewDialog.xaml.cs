using System.Windows;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Mostra o papel da cozinha na tela (para quem ainda não tem impressora).</summary>
public partial class TicketPreviewDialog : DialogWindow
{
    public TicketPreviewDialog(FrameworkElement paper)
    {
        InitializeComponent();
        Paper.Child = paper;
    }

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = false;
}
