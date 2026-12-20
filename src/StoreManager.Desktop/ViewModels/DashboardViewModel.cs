using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed record BarItem(string Label, decimal Value, double Ratio, string ValueText);

public sealed partial class DashboardViewModel(ApiClient api, SessionService session, IServiceProvider services, IDialogService dialogs)
    : PageViewModel(dialogs)
{
    public override string Title => "Painel";

    [ObservableProperty] private DashboardDto? _data;
    public ObservableCollection<BarItem> HourBars { get; } = [];

    public bool IsManager => session.IsManager;

    /// <summary>Saudação pelo horário: "Bom dia, Maria!".</summary>
    public string Greeting
    {
        get
        {
            var hour = DateTime.Now.Hour;
            var hello = hour < 12 ? "Bom dia" : hour < 18 ? "Boa tarde" : "Boa noite";
            var first = session.User?.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrEmpty(first) ? $"{hello}!" : $"{hello}, {first}!";
        }
    }

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Data = await api.GetAsync<DashboardDto>("/api/reports/dashboard");
        HourBars.Clear();
        var max = Data.TodayByHour.Count == 0 ? 1 : Data.TodayByHour.Max(h => h.Sales);
        foreach (var h in Data.TodayByHour)
            HourBars.Add(new BarItem($"{h.Hour:00}h", h.Sales, max == 0 ? 0 : (double)(h.Sales / max), h.Sales.ToString("C")));
    });

    /// <summary>Atalhos do painel: abre a tela pedida.</summary>
    [RelayCommand]
    private void GoTo(string screen)
    {
        var type = screen switch
        {
            "pos" => typeof(PosViewModel),
            "kitchen" => typeof(KitchenViewModel),
            "cash" => typeof(CashViewModel),
            "customers" => typeof(CustomersViewModel),
            "products" => typeof(ProductsViewModel),
            "stock" => typeof(StockViewModel),
            "financial" => typeof(FinancialViewModel),
            "reports" => typeof(ReportsViewModel),
            _ => null
        };
        if (type is not null) services.GetRequiredService<MainViewModel>().NavigateTo(type);
    }
}
