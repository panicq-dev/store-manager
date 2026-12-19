using System.Windows;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views.Dialogs;

public partial class PromptDialog : FluentWindow
{
    public PromptDialog(string message, string initial)
    {
        InitializeComponent();
        MessageText.Text = message;
        ValueBox.Text = initial;
        Loaded += (_, _) =>
        {
            Bar.Title = Title;
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    public string Value => ValueBox.Text;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
