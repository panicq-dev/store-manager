using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using StoreManager.Core.Services.WhatsApp;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Ligar o WhatsApp da loja (telefone, código do SMS e pronto) e dizer como ela atende.</summary>
public partial class WhatsAppSettingsDialog : DialogWindow
{
    private readonly WhatsAppService _wa;

    public WhatsAppSettingsDialog(WhatsAppService wa)
    {
        InitializeComponent();
        _wa = wa;
        UrlBox.Text = wa.ServerUrl;
        ServerPanel.Visibility = AppInfo.WhatsAppServer.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        OpenBox.IsChecked = wa.Open;
        DeliveryBox.IsChecked = wa.Delivery;
        FeeBox.Text = wa.Fee.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        Show(wa.Waiting is not null ? CodePanel : wa.Connected ? ReadyPanel : PhonePanel);
        if (wa.Connected && wa.Problem is { } p) Notice(p, ok: false);
    }

    private void Show(StackPanel panel)
    {
        foreach (var p in new[] { PhonePanel, CodePanel, ManualPanel, ReadyPanel })
            p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        NoticeBox.Visibility = Visibility.Collapsed;
        NumberText.Text = _wa.Number;
        CodeHint.Text = $"São 6 números, enviados para {_wa.Waiting?.Phone}. Pode levar um minuto.";
        if (panel == CodePanel) CodeBox.Focus();
        if (panel == PhonePanel) PhoneBox.Focus();
    }

    private async void OnSms(object sender, RoutedEventArgs e) => await RequestCode(call: false);
    private async void OnCall(object sender, RoutedEventArgs e) => await RequestCode(call: true);

    private async Task RequestCode(bool call)
    {
        if (Server() is not { } url) return;
        if (PhoneBox.Text.Count(char.IsDigit) < 10) { Notice("Digite o telefone com o DDD.", ok: false); return; }
        await Run(call ? "Pedindo a ligação..." : "Mandando o código...", async () =>
        {
            var (connected, warning) = await _wa.RequestCodeAsync(url, PhoneBox.Text.Trim(), call);
            CodeBox.Clear();
            Show(connected ? ReadyPanel : CodePanel);
            if (warning is not null) Notice(warning, ok: false);
        });
    }

    /// <summary>Com os 6 números digitados, confere sozinho.</summary>
    private void OnCodeChanged(object sender, TextChangedEventArgs e)
    {
        if (ConfirmButton.IsEnabled && CodeBox.Text.Count(char.IsDigit) == 6) OnConfirm(sender, e);
    }

    private async void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (CodeBox.Text.Count(char.IsDigit) != 6) { Notice("O código tem 6 números.", ok: false); return; }
        await Run("Ligando o número...", async () => Connected(await _wa.ConfirmCodeAsync(CodeBox.Text)));
    }

    private async void OnConnect(object sender, RoutedEventArgs e)
    {
        if (Server() is not { } url) return;
        if (!PhoneIdBox.Text.Trim().All(char.IsDigit) || PhoneIdBox.Text.Trim().Length < 5) { Notice("A identificação do número tem só números.", ok: false); return; }
        if (TokenBox.Password.Trim().Length < 20) { Notice("Cole o token de acesso da Meta.", ok: false); return; }
        await Run("Conferindo com a Meta...", async () =>
        {
            var warning = await _wa.ConnectAsync(url, PhoneIdBox.Text, TokenBox.Password, WabaBox.Text);
            TokenBox.Clear();
            Connected(warning);
        });
    }

    private void Connected(string? warning)
    {
        Show(ReadyPanel);
        if ((warning ?? _wa.Problem) is { } problem) Notice(problem, ok: false);
    }

    /// <summary>Trava os botões enquanto espera o servidor e mostra o erro, se houver.</summary>
    private async Task Run(string waiting, Func<Task> work)
    {
        Button[] buttons = [SmsButton, CallButton, ConfirmButton, ConnectButton];
        foreach (var b in buttons) b.IsEnabled = false;
        Notice(waiting, ok: null);
        try { await work(); }
        catch (WhatsAppException ex) { Notice(ex.Message, ok: false); }
        finally { foreach (var b in buttons) b.IsEnabled = true; }
    }

    private string? Server()
    {
        var url = UrlBox.Text.Trim().TrimEnd('/');
        if (url.StartsWith("https://") && url.Length > 12) return url;
        ServerPanel.Visibility = Visibility.Visible;
        Show(PhonePanel);
        Notice("Falta o endereço do servidor. Ele começa com https://", ok: false);
        return null;
    }

    private void OnManual(object sender, RoutedEventArgs e) => Show(ManualPanel);
    private void OnChangeNumber(object sender, RoutedEventArgs e) => Show(PhonePanel);

    private void OnBack(object sender, RoutedEventArgs e)
    {
        _wa.ForgetCode();
        Show(PhonePanel);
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
        if (!StoreManager.Desktop.Services.Dialogs.Confirm("Desligar o WhatsApp?", "O Vendaí para de receber pedidos pelo WhatsApp. Para voltar, é só ligar o número de novo.", "Desligar", danger: true)) return;
        await _wa.DisconnectAsync();
        Show(PhonePanel);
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
