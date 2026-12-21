using System.Windows;
using StoreManager.Core.Services.Payments;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Configurar Pix na tela (Mercado Pago ou PagBank) e cartão na maquininha (Mercado Pago Point).</summary>
public partial class PaymentSettingsDialog : DialogWindow
{
    private sealed record TerminalItem(string Id, string Label, bool IsPdv);

    private readonly PaymentGateway _gateway;

    public PaymentSettingsDialog(PaymentGateway gateway)
    {
        InitializeComponent();
        _gateway = gateway;
        var s = gateway.Load();
        (s.Pix switch { PixProviderKind.MercadoPago => PixMp, PixProviderKind.PagBank => PixPb, _ => PixNone }).IsChecked = true;
        (s.Card == CardProviderKind.MercadoPago ? CardMp : CardManual).IsChecked = true;
        MpToken.Password = s.MercadoPagoToken;
        MpEmail.Text = s.MercadoPagoEmail;
        if (s.MercadoPagoTerminal.Length > 0)
        {
            var saved = new TerminalItem(s.MercadoPagoTerminal, new Terminal(s.MercadoPagoTerminal, null).Display, true);
            TerminalBox.ItemsSource = new[] { saved };
            TerminalBox.SelectedItem = saved;
        }
        PbToken.Password = s.PagBankToken;
        PbEmail.Text = s.PagBankEmail;
        PbTaxId.Text = s.PagBankTaxId;
        PbSandbox.IsChecked = s.PagBankSandbox;
        TerminalBox.SelectionChanged += (_, _) => PdvButton.IsEnabled = TerminalBox.SelectedItem is TerminalItem { IsPdv: false };
        Refresh();
    }

    private void OnChoice(object sender, RoutedEventArgs e) => Refresh();

    /// <summary>Mostra só as contas que estão sendo usadas.</summary>
    private void Refresh()
    {
        if (MpPanel is null || PbPanel is null) return;
        var mpPix = PixMp.IsChecked == true;
        var mpCard = CardMp.IsChecked == true;
        MpPanel.Visibility = mpPix || mpCard ? Visibility.Visible : Visibility.Collapsed;
        MpEmailPanel.Visibility = mpPix ? Visibility.Visible : Visibility.Collapsed;
        MpTerminalPanel.Visibility = mpCard ? Visibility.Visible : Visibility.Collapsed;
        PbPanel.Visibility = PixPb.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private MercadoPagoClient Mp() => new(PaymentGateway.Http, MpToken.Password, MpEmail.Text, null);

    private async void OnFindTerminals(object sender, RoutedEventArgs e)
    {
        Notice("Procurando as maquininhas da sua conta...", ok: null);
        try
        {
            var list = await Mp().ListTerminalsAsync();
            var items = list.Select(t => new TerminalItem(t.Id, $"{t.Display}  ·  {(t.IsPdv ? "modo PDV" : "modo normal")}", t.IsPdv)).ToList();
            var keep = (TerminalBox.SelectedItem as TerminalItem)?.Id;
            TerminalBox.ItemsSource = items;
            TerminalBox.SelectedItem = items.FirstOrDefault(i => i.Id == keep) ?? items.FirstOrDefault();
            Notice(items.Count == 0
                ? "A chave funcionou, mas não achei maquininha Point nesta conta. Confira se ela está ligada à mesma conta do Mercado Pago."
                : items.Count == 1 ? "A chave funcionou e achei 1 maquininha." : $"A chave funcionou. Achei {items.Count} maquininhas, escolha a sua.", ok: items.Count > 0);
        }
        catch (PaymentException ex)
        {
            Notice(ex.Message, ok: false);
        }
    }

    private async void OnPdvMode(object sender, RoutedEventArgs e)
    {
        if (TerminalBox.SelectedItem is not TerminalItem t) return;
        try
        {
            await Mp().SetPdvModeAsync(t.Id);
            var updated = t with { IsPdv = true, Label = t.Label.Replace("modo normal", "modo PDV") };
            var items = ((IEnumerable<TerminalItem>)TerminalBox.ItemsSource).Select(i => i.Id == t.Id ? updated : i).ToList();
            TerminalBox.ItemsSource = items;
            TerminalBox.SelectedItem = updated;
            Notice("Modo PDV ativado. Agora desligue e ligue a maquininha para valer.", ok: true);
        }
        catch (PaymentException ex)
        {
            Notice(ex.Message, ok: false);
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var s = new PaymentSettings
        {
            Pix = PixMp.IsChecked == true ? PixProviderKind.MercadoPago : PixPb.IsChecked == true ? PixProviderKind.PagBank : PixProviderKind.Nenhum,
            Card = CardMp.IsChecked == true ? CardProviderKind.MercadoPago : CardProviderKind.Manual,
            MercadoPagoToken = MpToken.Password,
            MercadoPagoEmail = MpEmail.Text,
            MercadoPagoTerminal = (TerminalBox.SelectedItem as TerminalItem)?.Id ?? string.Empty,
            PagBankToken = PbToken.Password,
            PagBankEmail = PbEmail.Text,
            PagBankTaxId = PbTaxId.Text,
            PagBankSandbox = PbSandbox.IsChecked == true,
        };

        var problem = (s.Pix, s.Card) switch
        {
            _ when (s.Pix == PixProviderKind.MercadoPago || s.Card == CardProviderKind.MercadoPago) && s.MercadoPagoToken.Trim().Length == 0
                => "Cole o Access Token do Mercado Pago.",
            (PixProviderKind.MercadoPago, _) when !s.MercadoPagoEmail.Contains('@') => "Coloque um e-mail para o Pix do Mercado Pago.",
            (_, CardProviderKind.MercadoPago) when s.MercadoPagoTerminal.Length == 0 => "Clique em \"Buscar maquininhas\" e escolha a sua.",
            (PixProviderKind.PagBank, _) when s.PagBankToken.Trim().Length == 0 => "Cole o token do PagBank.",
            (PixProviderKind.PagBank, _) when !s.PagBankEmail.Contains('@') => "Coloque o e-mail da loja para o PagBank.",
            (PixProviderKind.PagBank, _) when s.PagBankTaxId.Count(char.IsDigit) is not (11 or 14) => "Coloque o CPF (11 números) ou CNPJ (14 números) da loja.",
            _ => null
        };
        if (problem is not null)
        {
            Notice(problem, ok: false);
            return;
        }
        _gateway.Save(s);
        DialogResult = true;
    }

    private void Notice(string text, bool? ok)
    {
        NoticeBox.Visibility = Visibility.Visible;
        NoticeText.Text = text;
        NoticeBox.SetResourceReference(BackgroundProperty, ok switch { true => "SuccessSoft", false => "DangerSoft", _ => "PrimarySoft" });
        NoticeBox.SetResourceReference(BorderBrushProperty, ok switch { true => "Success", false => "Danger", _ => "PrimarySoft" });
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
