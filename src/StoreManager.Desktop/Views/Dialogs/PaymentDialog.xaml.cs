using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using StoreManager.Core.Data;
using StoreManager.Core.Services.Payments;
using StoreManager.Desktop.Services;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>
/// Escolher a forma de pagamento. No dinheiro calcula o troco. Com integração, mostra o QR Code do Pix
/// ou manda a cobrança para a maquininha e espera a aprovação sozinho.
/// </summary>
public partial class PaymentDialog : DialogWindow
{
    private readonly decimal _total;
    private readonly string _description;
    private readonly IPixProvider? _pix;
    private readonly ICardTerminalProvider? _card;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2.5) };

    private PixCharge? _pixCharge;
    private string? _cardOrder;
    private PaymentState _cardState;
    private bool _checking;
    private bool _done;
    private bool _forceClose;

    public PaymentMethod Method { get; private set; } = PaymentMethod.Dinheiro;
    public decimal Received { get; private set; }
    /// <summary>Preenchidos quando o pagamento foi aprovado pela integração.</summary>
    public string? Provider { get; private set; }
    public string? Reference { get; private set; }

    public PaymentDialog(decimal total, string description, PaymentGateway gateway)
    {
        InitializeComponent();
        _total = total;
        _description = description;
        try
        {
            _pix = gateway.Pix();
            _card = gateway.Card();
        }
        catch (Exception)
        {
            // configuração quebrada não pode impedir a venda: cai no modo manual
        }
        TotalText.Text = total.ToString("C");
        SendCardText.Text = $"Enviar {total:C} para a maquininha";
        _poll.Tick += async (_, _) => await CheckAsync();
        UpdateChange();
        Loaded += (_, _) => ReceivedBox.Focus();
    }

    private bool Pending => !_done && ((_pixCharge is not null && Method == PaymentMethod.Pix) || _cardOrder is not null);

    // ---------- Forma de pagamento ----------

    private void OnMethod(object sender, RoutedEventArgs e)
    {
        if (CashPanel is null) return;
        Method = sender == Card ? PaymentMethod.Cartao : sender == Pix ? PaymentMethod.Pix : PaymentMethod.Dinheiro;
        var cash = Method == PaymentMethod.Dinheiro;
        var cardIntegrated = Method == PaymentMethod.Cartao && _card is not null;
        var pixIntegrated = Method == PaymentMethod.Pix && _pix is not null;

        CashPanel.Visibility = Show(cash);
        CardPanel.Visibility = Show(cardIntegrated);
        PixPanel.Visibility = Show(pixIntegrated);
        StatusBox.Visibility = Visibility.Collapsed;
        ManualButton.Visibility = Show(cardIntegrated || pixIntegrated);
        ConfirmButton.Visibility = Show(!cardIntegrated && !pixIntegrated);

        ManualHint.Visibility = Show(!cash && !cardIntegrated && !pixIntegrated);
        ManualHint.Text = Method == PaymentMethod.Cartao
            ? $"Digite {_total:C} na maquininha e passe o cartão. Quando aparecer \"aprovado\", clique em Confirmar."
            : $"Mostre a chave Pix da loja. Quando o dinheiro cair ({_total:C}), clique em Confirmar.";
        ConfirmText.Text = cash ? "Confirmar pagamento" : "Já foi aprovado, confirmar";

        if (pixIntegrated && _pixCharge is null) _ = CreatePixAsync();
        else if (pixIntegrated) SetStatus(Status.Working, "Esperando o cliente pagar...", "Quando o Pix cair, esta tela confirma sozinha.");
        UpdateChange();
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // ---------- Dinheiro ----------

    private void OnExact(object sender, RoutedEventArgs e) => ReceivedBox.Text = _total.ToString("0.00");

    private void OnQuick(object sender, RoutedEventArgs e) => ReceivedBox.Text = (string)((System.Windows.Controls.Button)sender).Tag;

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
        if (Method != PaymentMethod.Dinheiro)
        {
            ConfirmButton.IsEnabled = true;
            return;
        }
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

    // ---------- Pix na tela ----------

    private async Task CreatePixAsync()
    {
        if (_pix is null || _pixCharge is not null) return;
        QrImage.Source = null;
        QrLoading.Visibility = Visibility.Visible;
        CopyPixButton.IsEnabled = false;
        NewPixButton.Visibility = Visibility.Collapsed;
        PixProviderText.Text = $"Gerando o QR Code no {_pix.Name}...";
        PixExpiryText.Text = string.Empty;
        SetStatus(Status.Working, "Gerando o QR Code...", "Leva só alguns segundos.");
        try
        {
            var charge = await _pix.CreatePixAsync(_total, _description, NewReference());
            _pixCharge = charge;
            QrImage.Source = ToImage(charge.QrPng);
            CopyPixButton.IsEnabled = true;
            PixProviderText.Text = $"Valor: {_total:C} · {_pix.Name}";
            PixExpiryText.Text = $"Vale até {charge.ExpiresAt:HH:mm}.";
            SetStatus(Status.Working, "Esperando o cliente pagar...", "Quando o Pix cair, esta tela confirma sozinha.");
            _poll.Start();
        }
        catch (PaymentException ex)
        {
            PixProviderText.Text = "Não deu para gerar o QR Code.";
            NewPixButton.Visibility = Visibility.Visible;
            SetStatus(Status.Error, "Não deu para gerar o Pix", ex.Message);
        }
        finally
        {
            QrLoading.Visibility = Visibility.Collapsed;
        }
    }

    private void OnCopyPix(object sender, RoutedEventArgs e)
    {
        if (_pixCharge is null) return;
        try { Clipboard.SetText(_pixCharge.CopyPaste); }
        catch (System.Runtime.InteropServices.ExternalException) { return; }
        SetStatus(Status.Working, "Pix copia e cola copiado!", "Cole no WhatsApp do cliente, se ele estiver longe. A tela continua esperando o pagamento.");
    }

    private async void OnNewPix(object sender, RoutedEventArgs e)
    {
        await CancelPixQuietlyAsync();
        await CreatePixAsync();
    }

    private async Task CancelPixQuietlyAsync()
    {
        _poll.Stop();
        if (_pixCharge is { } old && _pix is not null)
        {
            try { await _pix.CancelPixAsync(old.Id); }
            catch (PaymentException) { /* vence sozinho */ }
        }
        _pixCharge = null;
    }

    // ---------- Cartão na maquininha ----------

    private async void OnSendCard(object sender, RoutedEventArgs e)
    {
        if (_card is null || _cardOrder is not null) return;
        SendCardButton.IsEnabled = false;
        MethodGrid.IsEnabled = false;
        SetStatus(Status.Working, "Enviando para a maquininha...", "Espere a maquininha mostrar o valor.");
        try
        {
            var kind = Debit.IsChecked == true ? CardKind.Debito : CardKind.Credito;
            _cardOrder = await _card.SendToTerminalAsync(_total, NewReference(), kind);
            _cardState = PaymentState.Aguardando;
            SetStatus(Status.Working, "Passe o cartão na maquininha", $"A cobrança de {_total:C} já está lá. Esta tela confirma sozinha quando aprovar.", canCancel: true);
            _poll.Start();
        }
        catch (PaymentException ex)
        {
            SendCardButton.IsEnabled = true;
            MethodGrid.IsEnabled = true;
            SetStatus(Status.Error, "Não deu para enviar", ex.Message);
        }
    }

    private async void OnCancelCharge(object sender, RoutedEventArgs e) => await CancelCardAsync();

    /// <summary>Cancela a cobrança do cartão. Retorna false se não deu (já está na tela da maquininha).</summary>
    private async Task<bool> CancelCardAsync()
    {
        if (_card is null || _cardOrder is null) return true;
        CancelChargeButton.IsEnabled = false;
        try
        {
            await _card.CancelCardAsync(_cardOrder);
            _poll.Stop();
            ResetCard();
            SetStatus(Status.Error, "Cobrança cancelada", "Nada foi cobrado. Dá para enviar de novo ou escolher outra forma.");
            return true;
        }
        catch (PaymentException ex)
        {
            SetStatus(Status.Error, "Não deu para cancelar daqui", ex.Message, canCancel: true);
            return false;
        }
        finally
        {
            CancelChargeButton.IsEnabled = true;
        }
    }

    private void ResetCard()
    {
        _cardOrder = null;
        SendCardButton.IsEnabled = true;
        MethodGrid.IsEnabled = true;
    }

    // ---------- Acompanhar o pagamento ----------

    private async Task CheckAsync()
    {
        if (_checking || _done) return;
        _checking = true;
        try
        {
            PaymentStatus status;
            string id;
            string provider;
            if (_cardOrder is not null && _card is not null)
            {
                id = _cardOrder;
                provider = _card.Name;
                status = await _card.GetCardStatusAsync(id);
                _cardState = status.State;
            }
            else if (_pixCharge is not null && _pix is not null && Method == PaymentMethod.Pix)
            {
                id = _pixCharge.Id;
                provider = _pix.Name;
                status = await _pix.GetPixStatusAsync(id);
            }
            else return;

            switch (status.State)
            {
                case PaymentState.Aprovado:
                    await ApproveAsync(provider, id);
                    break;
                case PaymentState.NaMaquininha:
                    SetStatus(Status.Working, "O cliente está pagando na maquininha...", "Espere aparecer \"aprovado\".");
                    break;
                case PaymentState.Aguardando:
                    break;
                default:
                    _poll.Stop();
                    var (title, text) = status.State switch
                    {
                        PaymentState.Recusado => ("Pagamento recusado", "O banco do cliente recusou. Tente de novo ou use outra forma."),
                        PaymentState.Expirado => ("O tempo acabou", "A cobrança venceu sem pagamento. Gere de novo."),
                        _ => ("Cobrança cancelada", "Nada foi cobrado. Dá para tentar de novo.")
                    };
                    if (_cardOrder is not null) ResetCard();
                    if (Method == PaymentMethod.Pix)
                    {
                        _pixCharge = null;
                        NewPixButton.Visibility = Visibility.Visible;
                    }
                    SetStatus(Status.Error, title, text);
                    break;
            }
        }
        catch (PaymentException)
        {
            StatusText.Text = "Sem resposta agora. Tentando de novo...";
        }
        finally
        {
            _checking = false;
        }
    }

    private async Task ApproveAsync(string provider, string id)
    {
        _done = true;
        _poll.Stop();
        Provider = provider;
        Reference = id;
        Received = _total;
        SetStatus(Status.Ok, "Pagamento aprovado!", $"{_total:C} recebido pelo {provider}.");
        ManualButton.Visibility = Visibility.Collapsed;
        await Task.Delay(1300);
        _forceClose = true;
        DialogResult = true;
    }

    // ---------- Confirmar / fechar ----------

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (!ConfirmButton.IsEnabled || ConfirmButton.Visibility != Visibility.Visible) return;
        Received = Method == PaymentMethod.Dinheiro ? ParseReceived() ?? _total : _total;
        if (_pixCharge is not null) _ = CancelPixQuietlyAsync(); // gerou Pix mas pagou de outro jeito
        _forceClose = true;
        DialogResult = true;
    }

    /// <summary>Internet caiu, cliente pagou em outra maquininha etc.: confirma sem a integração.</summary>
    private async void OnManual(object sender, RoutedEventArgs e)
    {
        if (!StoreManager.Desktop.Services.Dialogs.Confirm("Confirmar sem a integração?",
                $"Use só se o pagamento de {_total:C} já foi aprovado de outro jeito (outra maquininha, transferência...).", "Já recebi, confirmar"))
            return;
        if (_cardOrder is not null && !await CancelCardAsync()) return;
        await CancelPixQuietlyAsync();
        Received = _total;
        _forceClose = true;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_forceClose || !Pending) { _poll.Stop(); return; }
        e.Cancel = true;
        if (_done) return;
        if (_cardOrder is not null)
        {
            if (_cardState == PaymentState.NaMaquininha &&
                !StoreManager.Desktop.Services.Dialogs.Confirm("A cobrança ainda está na maquininha",
                    "Cancele na própria maquininha antes. Se o cliente pagar depois de fechar, a venda não fica registrada.", "Fechar mesmo assim", danger: true))
                return;
            if (_cardState != PaymentState.NaMaquininha && !await CancelCardAsync()) return;
        }
        await CancelPixQuietlyAsync();
        _forceClose = true;
        DialogResult = false;
    }

    // ---------- Visual ----------

    private enum Status { Working, Ok, Error }

    private void SetStatus(Status status, string title, string text, bool canCancel = false)
    {
        StatusBox.Visibility = Visibility.Visible;
        StatusTitle.Text = title;
        StatusText.Text = text;
        StatusRing.Visibility = Show(status == Status.Working);
        StatusIcon.Visibility = Show(status != Status.Working);
        StatusIcon.Symbol = status == Status.Ok ? SymbolRegular.CheckmarkCircle24 : SymbolRegular.ErrorCircle24;
        StatusIcon.SetResourceReference(ForegroundProperty, status == Status.Ok ? "Success" : "Danger");
        StatusBox.SetResourceReference(BackgroundProperty, status switch { Status.Ok => "SuccessSoft", Status.Error => "DangerSoft", _ => "PrimarySoft" });
        StatusBox.SetResourceReference(BorderBrushProperty, status switch { Status.Ok => "Success", Status.Error => "Danger", _ => "PrimarySoft" });
        CancelChargeButton.Visibility = Show(canCancel && _cardOrder is not null);
    }

    private static string NewReference() => $"venda-{Guid.NewGuid():N}"[..20];

    private static BitmapImage ToImage(byte[] png)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
