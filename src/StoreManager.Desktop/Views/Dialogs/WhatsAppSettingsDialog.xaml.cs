using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using StoreManager.Core.Services.Payments;
using StoreManager.Core.Services.WhatsApp;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Ligar o WhatsApp da loja (ler o QR Code e pronto) e dizer como ela atende.</summary>
public partial class WhatsAppSettingsDialog : DialogWindow
{
    private readonly WhatsAppService _wa;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _qr;
    private bool _busy;

    public WhatsAppSettingsDialog(WhatsAppService wa)
    {
        InitializeComponent();
        _wa = wa;
        OpenBox.IsChecked = wa.Open;
        DeliveryBox.IsChecked = wa.Delivery;
        FeeBox.Text = wa.Fee.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        _timer.Tick += async (_, _) => await PairAsync();
        Closed += async (_, _) =>
        {
            _timer.Stop();
            // Fechou sem ler: não deixa o robô gerando códigos à toa.
            if (!_wa.Connected) await LogoutAsync();
        };
        Show(wa.Connected ? ReadyPanel : QrPanel);
        if (wa.Problem is { } p) Notice(p, ok: false);
    }

    private void Show(StackPanel panel)
    {
        QrPanel.Visibility = panel == QrPanel ? Visibility.Visible : Visibility.Collapsed;
        ReadyPanel.Visibility = panel == ReadyPanel ? Visibility.Visible : Visibility.Collapsed;
        NoticeBox.Visibility = Visibility.Collapsed;
        NumberText.Text = _wa.Number;
        if (panel == QrPanel) _timer.Start(); else _timer.Stop();
    }

    /// <summary>Mostra o código atual e percebe quando o celular leu.</summary>
    private async Task PairAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var state = await _wa.PairAsync();
            if (state.Situacao == "ligado") { Show(ReadyPanel); return; }
            if (state.Situacao == "erro") Notice(state.Erro ?? "O WhatsApp recusou a conexão.", ok: false);
            if (state.Qr != _qr)
            {
                _qr = state.Qr;
                QrImage.Source = _qr is null ? null : PaymentDialog.ToImage(Qr.Png(_qr));
                QrWait.Text = "Conectando...";
            }
        }
        catch (WhatsAppException ex) { Notice(ex.Message, ok: false); }
        finally { _busy = false; }
    }

    private async Task LogoutAsync()
    {
        try { await _wa.DisconnectAsync(); }
        catch (WhatsAppException) { } // o robô já tinha fechado
    }

    private async void OnChangeNumber(object sender, RoutedEventArgs e)
    {
        await LogoutAsync();
        Show(QrPanel);
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        var text = FeeBox.Text.Replace("R$", "").Trim();
        if (!decimal.TryParse(text.Length == 0 ? "0" : text, NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out var fee) || fee < 0)
        {
            Notice("A taxa de entrega precisa ser um valor, tipo 5,00", ok: false);
            return;
        }
        _wa.Open = OpenBox.IsChecked == true;
        _wa.Delivery = DeliveryBox.IsChecked == true;
        _wa.Fee = fee;
        await _wa.RefreshAsync();
        DialogResult = true;
    }

    private async void OnDisconnect(object sender, RoutedEventArgs e)
    {
        if (!StoreManager.Desktop.Services.Dialogs.Confirm("Desligar o WhatsApp?", "O Vendaí para de receber pedidos pelo WhatsApp. Para voltar, é só ler o QR Code de novo.", "Desligar", danger: true)) return;
        await LogoutAsync();
        DialogResult = true;
    }

    private void Notice(string text, bool ok)
    {
        NoticeBox.Visibility = Visibility.Visible;
        NoticeText.Text = text;
        NoticeBox.SetResourceReference(BackgroundProperty, ok ? "SuccessSoft" : "DangerSoft");
        NoticeBox.SetResourceReference(BorderBrushProperty, ok ? "Success" : "Danger");
    }

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = false;
}
