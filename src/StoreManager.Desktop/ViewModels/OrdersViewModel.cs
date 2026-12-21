using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Pedido como aparece nos cartões e na lista.</summary>
public sealed record SaleCard(Sale Sale)
{
    public string Number => $"#{Sale.Number:000}";
    public string Type => Labels.Of(Sale.Type);
    public string? Customer => Sale.CustomerName;
    public string Time => Sale.CreatedAt.ToString("HH:mm");
    public decimal Total => Sale.Total;
    public string Items => string.Join(", ", Sale.Items.Select(i => $"{i.Quantity}x {i.ProductName}"));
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
    public ObservableCollection<SaleCard> Today { get; } = [];

    public bool IsAdmin => session.IsAdmin;

    [ObservableProperty] private decimal _todayTotal;

    public void Load()
    {
        Open.Clear();
        foreach (var s in store.GetOpenSales()) Open.Add(new SaleCard(s));
        Today.Clear();
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var s in store.GetSales(today, today)) Today.Add(new SaleCard(s));
        TodayTotal = Today.Where(s => !s.Cancelled).Sum(s => s.Total);
    }

    [RelayCommand]
    private void Continue(SaleCard card)
    {
        if (main.Sell.Lines.Count > 0 &&
            !Dialogs.Confirm("Trocar de pedido?", "Há itens na tela de vendas que ainda não foram salvos. Eles serão descartados.", "Trocar", danger: true))
            return;
        main.Sell.LoadSale(card.Sale);
        main.Go(Page.Vender);
    }

    [RelayCommand]
    private void Cancel(SaleCard card)
    {
        var what = card.Sale.Status == SaleStatus.Aberta ? "Este pedido em aberto" : "Esta venda já paga";
        if (!Dialogs.Confirm($"Cancelar o pedido {card.Number}?", $"{what} será cancelado e não vai contar no resumo.", "Cancelar pedido", danger: true))
            return;
        store.CancelSale(card.Sale.Id);
        Load();
        main.RefreshOpenOrders();
    }

    [RelayCommand]
    private void NewOrder() => main.Go(Page.Vender);
}
