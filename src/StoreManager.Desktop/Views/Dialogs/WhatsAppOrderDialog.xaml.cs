using System.Windows;
using StoreManager.Core.Services;
using StoreManager.Core.Services.WhatsApp;
using StoreManager.Desktop.Services;
using Wpf.Ui.Controls;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Pedido que chegou pelo WhatsApp: aceitar (vira pedido em aberto) ou recusar (o cliente é avisado).</summary>
public partial class WhatsAppOrderDialog : DialogWindow
{
    private sealed record Line(string Qty, string Name, string? Options, decimal Total);

    private readonly WhatsAppService _wa;
    private readonly WaOrder _order;
    private readonly string? _userName;

    public WhatsAppOrderDialog(WhatsAppService wa, WaOrder order, string? userName)
    {
        InitializeComponent();
        _wa = wa;
        _order = order;
        _userName = userName;
        TitleText.Text = $"Pedido #{order.Numero}";
        if (wa.Pending.Count > 1) Overline.Text = $"PEDIDO NOVO PELO WHATSAPP · MAIS {wa.Pending.Count - 1} ESPERANDO";
        CustomerText.Text = $"{order.CustomerLabel}  ·  {order.PhoneLabel}";
        WhereText.Text = order.WhereLabel;
        WhereIcon.Symbol = order.IsDelivery ? SymbolRegular.VehicleCar24 : SymbolRegular.BuildingShop24;
        PayText.Text = order.PaymentLabel;
        var lines = order.Itens.Select(i => new Line($"{i.Qtd}x", i.Nome, i.Opcoes, i.Preco * i.Qtd)).ToList();
        if (order.Taxa > 0) lines.Add(new Line("", "Taxa de entrega", null, order.Taxa));
        ItemsList.ItemsSource = lines;
        TotalText.Text = order.Total.ToString("C");
    }

    /// <summary>O pedido que virou venda em aberto (quando aceito).</summary>
    public Core.Data.Sale? Sale { get; private set; }

    /// <summary>Quando o pedido foi aceito mas a mensagem não chegou ao cliente.</summary>
    public string? Warning { get; private set; }

    private async void OnAccept(object sender, RoutedEventArgs e)
    {
        Busy(true, "Avisando o cliente...");
        try
        {
            var (sale, warning) = await _wa.AcceptAsync(_order, _userName);
            Sale = sale;
            Warning = warning;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Busy(false, ex is WhatsAppException or StoreException ? ex.Message : "Não consegui aceitar: " + ex.Message, ok: false);
        }
    }

    private async void OnRefuse(object sender, RoutedEventArgs e)
    {
        var reason = StoreManager.Desktop.Services.Dialogs.Prompt("Recusar o pedido", "Quer contar o motivo para o cliente? Pode deixar em branco.", null, "Acabou o açaí de 700 ml");
        if (reason is null) return;
        Busy(true, "Avisando o cliente...");
        try
        {
            var warning = await _wa.RefuseAsync(_order, reason.Length == 0 ? null : reason);
            if (warning is not null) StoreManager.Desktop.Services.Dialogs.Info("Pedido recusado", warning);
            DialogResult = false;
        }
        catch (Exception ex)
        {
            Busy(false, ex is WhatsAppException ? ex.Message : "Não consegui recusar: " + ex.Message, ok: false);
        }
    }

    private void Busy(bool busy, string text, bool? ok = null)
    {
        AcceptButton.IsEnabled = RefuseButton.IsEnabled = !busy;
        NoticeBox.Visibility = Visibility.Visible;
        NoticeText.Text = text;
        NoticeBox.SetResourceReference(BackgroundProperty, ok == false ? "DangerSoft" : "PrimarySoft");
        NoticeBox.SetResourceReference(BorderBrushProperty, ok == false ? "Danger" : "PrimarySoft");
    }

    private void OnLater(object sender, RoutedEventArgs e) => DialogResult = false;
}
