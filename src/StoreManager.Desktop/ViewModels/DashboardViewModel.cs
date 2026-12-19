using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed record BarItem(string Label, decimal Value, double Ratio, string ValueText);

public sealed partial class DashboardViewModel(ApiClient api, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Painel";

    [ObservableProperty] private DashboardDto? _data;
    public ObservableCollection<BarItem> HourBars { get; } = [];

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Data = await api.GetAsync<DashboardDto>("/api/reports/dashboard");
        HourBars.Clear();
        var max = Data.TodayByHour.Count == 0 ? 1 : Data.TodayByHour.Max(h => h.Sales);
        foreach (var h in Data.TodayByHour)
            HourBars.Add(new BarItem($"{h.Hour:00}h", h.Sales, max == 0 ? 0 : (double)(h.Sales / max), h.Sales.ToString("C")));
    });
}
