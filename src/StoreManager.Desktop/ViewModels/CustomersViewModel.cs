using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.Views.Dialogs;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Cliente como aparece na lista.</summary>
public sealed record CustomerRow(CustomerInfo Info)
{
    public Customer Customer => Info.Customer;
    public string Name => Customer.Name;
    public string Initial => Name.Trim()[..1].ToUpperInvariant();
    public string? Phone => Customer.Phone;
    public string Purchases => Info.Purchases switch { 0 => "Nenhuma compra ainda", 1 => "1 compra", var n => $"{n} compras" };
    public decimal Spent => Info.Spent;
    public string LastPurchase => Info.LastPurchase is { } d ? $"Última: {d:dd/MM/yyyy}" : string.Empty;
}

public sealed partial class CustomersViewModel(StoreService store, Session session, MainViewModel main) : ObservableObject, IPage
{
    public ObservableCollection<CustomerRow> Customers { get; } = [];
    public ObservableCollection<SaleCard> History { get; } = [];

    public bool IsAdmin => session.IsAdmin;

    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private CustomerRow? _selected;
    [ObservableProperty] private int _total;
    [ObservableProperty] private decimal _averageTicket;
    [ObservableProperty] private string _favorite = "—";

    partial void OnSearchChanged(string value) => Load();

    public void Load()
    {
        var keep = Selected?.Customer.Id;
        var list = store.GetCustomers(Search);
        Customers.Clear();
        foreach (var c in list) Customers.Add(new CustomerRow(c));
        if (string.IsNullOrWhiteSpace(Search)) Total = Customers.Count;
        Selected = Customers.FirstOrDefault(c => c.Customer.Id == keep) ?? Customers.FirstOrDefault();
    }

    partial void OnSelectedChanged(CustomerRow? value)
    {
        History.Clear();
        AverageTicket = 0;
        Favorite = "—";
        if (value is null) return;
        var sales = store.GetCustomerSales(value.Customer.Id);
        foreach (var s in sales) History.Add(new SaleCard(s));
        var paid = sales.Where(s => s.Status == SaleStatus.Paga).ToList();
        AverageTicket = paid.Count == 0 ? 0 : Math.Round(paid.Sum(s => s.Total) / paid.Count, 2);
        Favorite = paid.SelectMany(s => s.Items).GroupBy(i => i.ProductName)
            .OrderByDescending(g => g.Sum(i => i.Quantity)).Select(g => g.Key).FirstOrDefault() ?? "—";
    }

    [RelayCommand]
    private void New()
    {
        var dialog = new CustomerDialog(store, null, Search);
        if (dialog.ShowDialog() != true || dialog.Saved is null) return;
        Search = string.Empty;
        Load();
        Selected = Customers.FirstOrDefault(c => c.Customer.Id == dialog.Saved.Id) ?? Selected;
    }

    [RelayCommand]
    private void Edit()
    {
        if (Selected is null) return;
        if (new CustomerDialog(store, Selected.Customer).ShowDialog() == true) Load();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is null) return;
        if (!Dialogs.Confirm($"Apagar {Selected.Name}?", "O cadastro sai da lista. As vendas continuam no resumo, só sem o nome ligado.", "Apagar cliente", danger: true))
            return;
        store.DeleteCustomer(Selected.Customer.Id);
        Selected = null;
        Load();
    }

    /// <summary>Vai para a tela de vendas com este cliente já escolhido.</summary>
    [RelayCommand]
    private void Sell()
    {
        if (Selected is null) return;
        main.Go(Page.Vender);
        main.Sell.StartFor(Selected.Customer);
    }
}
