using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using StoreManager.Contracts;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed record PeriodPreset(string Label, Func<DateTime, (DateTime From, DateTime To)> Range)
{
    public override string ToString() => Label;
}

/// <summary>Relatórios por período com comparação automática (ou escolhida) e exportação CSV.</summary>
public sealed partial class ReportsViewModel(ApiClient api, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Relatórios";

    public IReadOnlyList<PeriodPreset> Presets { get; } =
    [
        new("Hoje", t => (t, t)),
        new("Ontem", t => (t.AddDays(-1), t.AddDays(-1))),
        new("Últimos 7 dias", t => (t.AddDays(-6), t)),
        new("Últimos 30 dias", t => (t.AddDays(-29), t)),
        new("Este mês", t => (new DateTime(t.Year, t.Month, 1), t)),
        new("Mês passado", t => (new DateTime(t.Year, t.Month, 1).AddMonths(-1), new DateTime(t.Year, t.Month, 1).AddDays(-1))),
        new("Este ano", t => (new DateTime(t.Year, 1, 1), t))
    ];

    [ObservableProperty] private PeriodPreset? _selectedPreset;
    [ObservableProperty] private DateTime _from = DateTime.Today.AddDays(-6);
    [ObservableProperty] private DateTime _to = DateTime.Today;
    [ObservableProperty] private bool _customCompare;
    [ObservableProperty] private DateTime _compareFrom = DateTime.Today.AddDays(-13);
    [ObservableProperty] private DateTime _compareTo = DateTime.Today.AddDays(-7);
    [ObservableProperty] private PeriodComparisonDto? _report;
    [ObservableProperty] private string _comparedLabel = string.Empty;

    public ObservableCollection<BarItem> DayBars { get; } = [];
    public ObservableCollection<BarItem> HourBars { get; } = [];

    partial void OnSelectedPresetChanged(PeriodPreset? value)
    {
        if (value is null) return;
        (From, To) = value.Range(DateTime.Today);
        _ = LoadAsync();
    }

    public override Task LoadAsync()
    {
        SelectedPreset ??= Presets[2];
        return RunAsync(async () =>
        {
            var url = $"/api/reports/compare?from={D(From)}&to={D(To)}";
            if (CustomCompare) url += $"&compareFrom={D(CompareFrom)}&compareTo={D(CompareTo)}";
            Report = await api.GetAsync<PeriodComparisonDto>(url);
            ComparedLabel = $"Comparando {Report.Current.From:dd/MM/yyyy}–{Report.Current.To:dd/MM/yyyy} com {Report.Previous.From:dd/MM/yyyy}–{Report.Previous.To:dd/MM/yyyy}";

            DayBars.Clear();
            var maxDay = Report.Current.ByDay.Count == 0 ? 0 : Report.Current.ByDay.Max(d => d.Sales);
            foreach (var d in Report.Current.ByDay)
                DayBars.Add(new BarItem(d.Date.ToString("ddd dd/MM", CultureInfo.CurrentCulture), d.Sales, maxDay == 0 ? 0 : (double)(d.Sales / maxDay), $"{d.Sales:C} · {d.Orders} ped."));
            HourBars.Clear();
            var maxHour = Report.Current.ByHour.Count == 0 ? 0 : Report.Current.ByHour.Max(h => h.Sales);
            foreach (var h in Report.Current.ByHour)
                HourBars.Add(new BarItem($"{h.Hour:00}h", h.Sales, maxHour == 0 ? 0 : (double)(h.Sales / maxHour), $"{h.Sales:C} · {h.Orders} ped."));
        });
    }

    private static string D(DateTime d) => DateOnly.FromDateTime(d).ToString("yyyy-MM-dd");

    [RelayCommand]
    private Task ApplyAsync() => LoadAsync();

    [RelayCommand]
    private void ExportCsv()
    {
        if (Report is null) return;
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = $"relatorio_{D(From)}_{D(To)}.csv"
        };
        if (dialog.ShowDialog() != true) return;

        var c = Report.Current;
        var sb = new StringBuilder();
        sb.AppendLine($"Relatório;{c.From:dd/MM/yyyy} a {c.To:dd/MM/yyyy}");
        sb.AppendLine();
        sb.AppendLine("Indicador;Período;Anterior;Variação %");
        foreach (var m in Report.Metrics)
            sb.AppendLine($"{m.Metric};{m.Current:N2};{m.Previous:N2};{(m.ChangePercent is { } p ? p.ToString("N1") : "-")}");
        sb.AppendLine();
        sb.AppendLine("Forma de pagamento;Quantidade;Valor");
        foreach (var p in c.ByPaymentMethod) sb.AppendLine($"{Labels.Of(p.Method)};{p.Count};{p.Amount:N2}");
        sb.AppendLine();
        sb.AppendLine("Produto;Quantidade;Receita");
        foreach (var p in c.TopProducts) sb.AppendLine($"{p.Name};{p.Quantity:0.###};{p.Revenue:N2}");
        sb.AppendLine();
        sb.AppendLine("Dia;Vendas;Pedidos");
        foreach (var d in c.ByDay) sb.AppendLine($"{d.Date:dd/MM/yyyy};{d.Sales:N2};{d.Orders}");
        sb.AppendLine();
        sb.AppendLine("Despesa por categoria;Valor");
        foreach (var e in c.ExpensesByCategory) sb.AppendLine($"{e.Category};{e.Amount:N2}");

        // BOM UTF-8 + ponto e vírgula: abre certo no Excel em português.
        File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
        StatusMessage = $"Exportado para {dialog.FileName}";
    }
}
