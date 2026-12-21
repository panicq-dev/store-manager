using System.Globalization;
using System.Windows;
using StoreManager.Core.Services.WhatsApp;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Ligar o número oficial do WhatsApp (Meta) ao Vendaí e dizer como a loja atende.</summary>
public partial class WhatsAppSettingsDialog : DialogWindow
{
    private readonly WhatsAppService _wa;

    public WhatsAppSettingsDialog(WhatsAppService wa)
    {
        InitializeComponent();
        _wa = wa;
        UrlBox.Text = wa.ServerUrl;
        OpenBox.IsChecked = wa.Open;
        DeliveryBox.IsChecked = wa.Delivery;
        FeeBox.Text = wa.Fee.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        ShowState(changing: false);
        if (wa.Problem is { } p) Notice(p, ok: false);
    }

    private void ShowState(bool changing)
    {
        var on = _wa.Connected && !changing;
        ConnectedBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ConnectPanel.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        DisconnectButton.Visibility = _wa.Connected ? Visibility.Visible : Visibility.Collapsed;
        ConnectedText.Text = $"Conectado ao número {_wa.Number}";
    }

    private void OnChangeNumber(object sender, RoutedEventArgs e) => ShowState(changing: true);

    private async void OnConnect(object sender, RoutedEventArgs e)
    {
        var url = UrlBox.Text.Trim();
        if (!url.StartsWith("https://")) { Notice("Cole o endereço do servidor, começando com https://", ok: false); return; }
        if (!PhoneIdBox.Text.Trim().All(char.IsDigit) || PhoneIdBox.Text.Trim().Length < 5) { Notice("A identificação do número tem só números.", ok: false); return; }
        if (TokenBox.Password.Trim().Length < 20) { Notice("Cole o token de acesso da Meta.", ok: false); return; }
        ConnectButton.IsEnabled = false;
        Notice("Conferindo com a Meta...", ok: null);
        try
        {
            if (!SaveOptions()) return;
            var (number, warning) = await _wa.ConnectAsync(url, PhoneIdBox.Text, TokenBox.Password, WabaBox.Text);
            TokenBox.Password = string.Empty;
            ShowState(changing: warning is not null);
            var problem = warning ?? _wa.Problem;
            Notice(problem ?? $"Pronto! O número {number} já está atendendo. Mande um \"oi\" para ele de outro celular para testar.", ok: problem is null);
        }
        catch (WhatsAppException ex)
        {
            Notice(ex.Message, ok: false);
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private bool SaveOptions()
    {
        var text = FeeBox.Text.Replace("R$", "").Trim();
        if (text.Length == 0) text = "0";
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out var fee) || fee < 0)
        {
            Notice("A taxa de entrega precisa ser um valor, ex.: 5,00", ok: false);
            return false;
        }
        _wa.Open = OpenBox.IsChecked == true;
        _wa.Delivery = DeliveryBox.IsChecked == true;
        _wa.Fee = fee;
        return true;
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (!SaveOptions()) return;
        await _wa.RefreshAsync();
        DialogResult = true;
    }

    private async void OnDisconnect(object sender, RoutedEventArgs e)
    {
        if (!StoreManager.Desktop.Services.Dialogs.Confirm("Desligar o WhatsApp?", "O Vendaí para de receber pedidos pelo WhatsApp. Para voltar, é só conectar de novo.", "Desligar", danger: true)) return;
        await _wa.DisconnectAsync();
        ShowState(changing: false);
        Notice("WhatsApp desligado neste computador.", ok: true);
    }

    private void Notice(string text, bool? ok)
    {
        NoticeBox.Visibility = Visibility.Visible;
        NoticeText.Text = text;
        NoticeBox.SetResourceReference(BackgroundProperty, ok switch { true => "SuccessSoft", false => "DangerSoft", _ => "PrimarySoft" });
        NoticeBox.SetResourceReference(BorderBrushProperty, ok switch { true => "Success", false => "Danger", _ => "PrimarySoft" });
    }

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = false;
}
