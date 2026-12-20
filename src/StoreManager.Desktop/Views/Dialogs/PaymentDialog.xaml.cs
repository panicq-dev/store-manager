using System.Windows;
using System.Windows.Controls;
using StoreManager.Core.Data;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Escolher a forma de pagamento e, no dinheiro, calcular o troco.</summary>
public partial class PaymentDialog : DialogWindow
{
    private readonly decimal _total;

    public PaymentMethod Method { get; private set; } = PaymentMethod.Dinheiro;
    public decimal Received { get; private set; }

    public PaymentDialog(decimal total)
    {
        InitializeComponent();
        _total = total;
        TotalText.Text = total.ToString("C");
        UpdateChange();
        Loaded += (_, _) => ReceivedBox.Focus();
    }

    private void OnMethod(object sender, RoutedEventArgs e)
    {
        if (CashPanel is null) return;
        Method = sender == Card ? PaymentMethod.Cartao : sender == Pix ? PaymentMethod.Pix : PaymentMethod.Dinheiro;
        var cash = Method == PaymentMethod.Dinheiro;
        CashPanel.Visibility = cash ? Visibility.Visible : Visibility.Collapsed;
        OtherHint.Visibility = cash ? Visibility.Collapsed : Visibility.Visible;
        UpdateChange();
    }

    private void OnExact(object sender, RoutedEventArgs e) => ReceivedBox.Text = _total.ToString("0.00");

    private void OnQuick(object sender, RoutedEventArgs e) => ReceivedBox.Text = (string)((Button)sender).Tag;

    private void OnReceivedChanged(object sender, TextChangedEventArgs e) => UpdateChange();

    private decimal? ParseReceived()
    {
        var text = ReceivedBox?.Text.Replace("R$", "").Trim() ?? string.Empty;
        if (text.Length == 0) return null;
        return decimal.TryParse(text, out var v) ? v : -1;
    }

    private void UpdateChange()
    {
        if (ChangeText is null) return;
        var received = ParseReceived();
        if (received is null)
        {
            ChangeText.Text = "—";
            ChangeHint.Text = "Digite o valor ou use os botões. Vazio = valor exato.";
            ConfirmButton.IsEnabled = true;
            return;
        }
        if (received < 0)
        {
            ChangeText.Text = "—";
            ChangeHint.Text = "Digite só números, por exemplo 50 ou 32,50.";
            ConfirmButton.IsEnabled = false;
            return;
        }
        var change = received.Value - _total;
        ChangeText.Text = change >= 0 ? change.ToString("C") : "—";
        ChangeHint.Text = change >= 0 ? "Confira antes de entregar." : $"Faltam {(-change):C} para completar o total.";
        ConfirmButton.IsEnabled = change >= 0;
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (!ConfirmButton.IsEnabled) return;
        Received = Method == PaymentMethod.Dinheiro ? ParseReceived() ?? _total : _total;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
