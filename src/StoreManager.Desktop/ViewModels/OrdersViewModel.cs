using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Pedido como aparece nos cartões e na lista.</summary>
public sealed record SaleCard(Sale Sale, long? WhatsAppId = null)
{
    /// <summary>Texto do botão que avisa o cliente do WhatsApp (só em pedido que veio de lá).</summary>
    public string? WhatsAppNotify => WhatsAppId is null ? null
        : Sale.Type == OrderType.Delivery ? "Avisar: saiu para entrega" : "Avisar: está pronto";
    public string Number => $"#{Sale.Number:000}";
    public string Type => Labels.Of(Sale.Type);
    public string? Customer => Sale.CustomerName;
    public string Time => Sale.CreatedAt.ToString("HH:mm");
    public decimal Total => Sale.Total;
    public string Items => string.Join(", ", Sale.Items.Select(i =>
        $"{i.Quantity}x {i.ProductName}" + (i.Options is { Length: > 0 } o ? $" ({o})" : string.Empty)));
    public int? Tab => Sale.TabNumber;
    public string Title => Sale.TabNumber is { } t ? $"Comanda {t}" : Number;
    /// <summary>Itens um por linha, com os complementos e a observação (para a cozinha).</summary>
    public string Detail => string.Join("\n", Sale.Items.Select(i =>
        $"{i.Quantity}x {i.ProductName}"
        + (i.Options is { Length: > 0 } o ? "\n   " + o.Replace(" · ", "\n   ") : string.Empty)
        + (i.Notes is { Length: > 0 } n ? $"\n   Obs: {n}" : string.Empty)));
    /// <summary>Há quanto tempo foi pago (fila da cozinha).</summary>
    public string Waiting
    {
        get
        {
            var span = DateTime.Now - (Sale.PaidAt ?? Sale.CreatedAt);
            return span.TotalMinutes < 1 ? "agora" : span.TotalHours < 1 ? $"há {(int)span.TotalMinutes} min" : $"há {(int)span.TotalHours}h{span.Minutes:00}";
        }
    }
    /// <summary>Há quanto tempo a comanda está aberta. Ex.: "há 25 min".</summary>
    public string Elapsed
    {
        get
        {
            var span = DateTime.Now - Sale.CreatedAt;
            return span.TotalMinutes < 1 ? "agora" : span.TotalHours < 1 ? $"há {(int)span.TotalMinutes} min" : $"há {(int)span.TotalHours}h{span.Minutes:00}";
        }
    }
    public int ItemCount => Sale.Items.Sum(i => i.Quantity);
    public string Date => Sale.CreatedAt.ToString("dd/MM/yyyy HH:mm");
    public string Method => Sale.Status switch
    {
        SaleStatus.Cancelada => "Cancelada",
        SaleStatus.Aberta => "Em aberto",
        _ => Labels.Of(Sale.PaymentMethod) + (Sale.PaymentProvider is { } p ? $" · {p}" : string.Empty)
    };
    public bool Cancelled => Sale.Status == SaleStatus.Cancelada;
}

public sealed partial class OrdersViewModel(StoreService store, Session session, MainViewModel main) : ObservableObject, IPage
{
    public ObservableCollection<SaleCard> Open { get; } = [];
    /// <summary>Pagos que a cozinha ainda está fazendo.</summary>
    public ObservableCollection<SaleCard> InProgress { get; } = [];

    /// <summary>Último concluído, para poder desfazer.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LastDoneText))] private SaleCard? _lastDone;
    public string LastDoneText => LastDone is null ? string.Empty : $"{LastDone.Title} concluído.";
    /// <summary>Comandas abertas (pedidos com número de comanda).</summary>
    public ObservableCollection<SaleCard> Tabs { get; } = [];

    [ObservableProperty] private string _tabSearch = string.Empty;
    [ObservableProperty] private decimal _tabsTotal;
    public ObservableCollection<SaleCard> Today { get; } = [];

    public bool IsAdmin => session.IsAdmin;
    public MainViewModel Main => main;
    /// <summary>Só mostra o botão Conversas com o WhatsApp ligado.</summary>
    [ObservableProperty] private bool _hasWhatsApp;

    [ObservableProperty] private decimal _todayTotal;

    public void Load()
    {
        HasWhatsApp = main.WhatsApp.Connected;
        Open.Clear();
        Tabs.Clear();
        InProgress.Clear();
        foreach (var s in store.GetInProgress()) InProgress.Add(new SaleCard(s, main.WhatsApp.OrderIdOf(s.Id)));
        foreach (var s in store.GetOpenSales())
            (s.TabNumber is null ? Open : Tabs).Add(new SaleCard(s, main.WhatsApp.OrderIdOf(s.Id)));
        var sorted = Tabs.OrderBy(t => t.Tab).ToList();
        Tabs.Clear();
        foreach (var t in sorted) Tabs.Add(t);
        TabsTotal = Tabs.Sum(t => t.Total);
        Today.Clear();
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var s in store.GetSales(today, today)) Today.Add(new SaleCard(s));
        TodayTotal = Today.Where(s => !s.Cancelled).Sum(s => s.Total);
    }

    [RelayCommand]
    private void Continue(SaleCard card)
    {
        if (main.Sell.Lines.Count > 0 &&
            !Dialogs.Confirm("Trocar de pedido?", "O pedido que está na tela de vendas não foi guardado e vai se perder.", "Trocar", danger: true))
            return;
        main.Sell.LoadSale(card.Sale);
        main.Go(Page.Vender);
    }

    /// <summary>Digita o número e abre a comanda direto.</summary>
    [RelayCommand]
    private void OpenTab()
    {
        if (!int.TryParse(TabSearch.Trim(), out var number) || number <= 0) return;
        var card = Tabs.FirstOrDefault(t => t.Tab == number);
        TabSearch = string.Empty;
        if (card is null)
        {
            Dialogs.Info($"Comanda {number} está livre", "Para abrir, monte o pedido em Vender e toque em \"Na comanda\".");
            return;
        }
        Continue(card);
    }

    [RelayCommand]
    private async Task Cancel(SaleCard card)
    {
        var what = card.Tab is { } t ? $"A comanda {t}" : card.Sale.Status == SaleStatus.Aberta ? "Este pedido em aberto" : "Esta venda já paga";
        if (!Dialogs.Confirm(card.Tab is { } n ? $"Cancelar a comanda {n}?" : $"Cancelar o pedido {card.Number}?", $"{what} vai ser cancelado e sai das contas do resumo.", "Cancelar pedido", danger: true))
            return;
        store.CancelSale(card.Sale.Id);
        Load();
        main.RefreshOpenOrders();
        if (main.WhatsApp.OrderIdOf(card.Sale.Id) is not { } id
            || !Dialogs.Confirm("Avisar o cliente?", "Mandar no WhatsApp que o pedido foi cancelado?", "Avisar no WhatsApp")) return;
        try { if (await main.WhatsApp.NotifyAsync(id, "cancelado") is { } warning) Dialogs.Info("WhatsApp", warning); }
        catch (Core.Services.WhatsApp.WhatsAppException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private async Task Done(SaleCard card)
    {
        store.CompleteSale(card.Sale.Id);
        LastDone = card;
        Load();
        if (card.WhatsAppId is not null && Dialogs.Confirm("Avisar o cliente?",
                card.Sale.Type == OrderType.Delivery ? "Mandar no WhatsApp que o pedido saiu para entrega?" : "Mandar no WhatsApp que o pedido está pronto para retirar?",
                "Avisar no WhatsApp"))
            await NotifyWhatsApp(card);
    }

    [RelayCommand]
    private void UndoDone()
    {
        if (LastDone is null) return;
        store.CompleteSale(LastDone.Sale.Id, done: false);
        LastDone = null;
        Load();
    }

    [RelayCommand]
    private void Print(SaleCard card)
    {
        try
        {
            main.Printer.Print(card.Sale);
            Load();
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private async Task NotifyWhatsApp(SaleCard card)
    {
        if (card.WhatsAppId is not { } id) return;
        var delivery = card.Sale.Type == OrderType.Delivery;
        try
        {
            var warning = await main.WhatsApp.NotifyAsync(id, delivery ? "saiu" : "pronto");
            if (warning is not null) Dialogs.Info("WhatsApp", warning);
            else Dialogs.Info("Cliente avisado", delivery ? "Ele já sabe que o pedido saiu para entrega." : "Ele já sabe que pode vir buscar.");
        }
        catch (Core.Services.WhatsApp.WhatsAppException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private void NewOrder() => main.Go(Page.Vender);
}
