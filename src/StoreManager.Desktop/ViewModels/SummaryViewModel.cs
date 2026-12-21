using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Controls;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public enum Period { Hoje, Ontem, Semana, Mes, MesPassado }

/// <summary>Linha com barra proporcional (mais vendidos, formas de pagamento).</summary>
public sealed record BarRow(string Label, string Detail, string Value, double Ratio);

public sealed partial class SummaryViewModel(StoreService store) : ObservableObject, IPage
{
    [ObservableProperty] private Period _period = Period.Hoje;
    [ObservableProperty] private string _rangeText = string.Empty;
    [ObservableProperty] private string _compareText = string.Empty;
    [ObservableProperty] private PeriodSummary? _current;
    [ObservableProperty] private decimal? _revenueChange;
    [ObservableProperty] private decimal? _ordersChange;
    [ObservableProperty] private bool _profitPositive = true;
    [ObservableProperty] private ChartData? _periodChart;
    [ObservableProperty] private ChartData? _monthsChart;
    [ObservableProperty] private string _chartTitle = string.Empty;
    [ObservableProperty] private string _chartLegendA = string.Empty;
    [ObservableProperty] private string _chartLegendB = string.Empty;
    [ObservableProperty] private string _chartVerdict = string.Empty;

    public ObservableCollection<BarRow> Top { get; } = [];
    public ObservableCollection<BarRow> Methods { get; } = [];
    public ObservableCollection<Expense> Expenses { get; } = [];
    public IReadOnlyList<string> ExpenseCategories => StoreService.ExpenseCategories;

    // Formulário de despesa
    [ObservableProperty] private string _expenseDescription = string.Empty;
    [ObservableProperty] private string _expenseCategory = StoreService.ExpenseCategories[0];
    [ObservableProperty] private string _expenseAmount = string.Empty;
    [ObservableProperty] private DateTime _expenseDate = DateTime.Today;

    partial void OnPeriodChanged(Period value) => Load();

    private (DateOnly From, DateOnly To) Range()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        return Period switch
        {
            Period.Ontem => (today.AddDays(-1), today.AddDays(-1)),
            Period.Semana => (today.AddDays(-6), today),
            Period.Mes => (monthStart, today),
            Period.MesPassado => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            _ => (today, today)
        };
    }

    public void Load()
    {
        var (from, to) = Range();
        var (pFrom, pTo) = Period switch
        {
            // mês atual compara com os mesmos dias do mês anterior; mês passado com o anterior a ele
            Period.Mes => (from.AddMonths(-1), to.AddMonths(-1)),
            Period.MesPassado => (from.AddMonths(-1), from.AddDays(-1)),
            _ => StoreService.PreviousPeriod(from, to)
        };
        var now = store.Summarize(from, to);
        var before = store.Summarize(pFrom, pTo);
        Current = now;
        RevenueChange = StoreService.PercentChange(now.Revenue, before.Revenue);
        OrdersChange = StoreService.PercentChange(now.SalesCount, before.SalesCount);
        ProfitPositive = now.Profit >= 0;
        RangeText = from == to ? from.ToString("dddd, dd/MM/yyyy") : $"{from:dd/MM} até {to:dd/MM/yyyy}";
        CompareText = pFrom == pTo ? $"comparado a {pFrom:dd/MM}" : $"comparado a {pFrom:dd/MM}–{pTo:dd/MM}";

        BuildCharts(from, to, pFrom, pTo, now.Revenue, before.Revenue);

        Top.Clear();
        var maxQty = now.TopProducts.Count == 0 ? 1 : now.TopProducts.Max(p => p.Quantity);
        foreach (var p in now.TopProducts)
            Top.Add(new BarRow(p.Name, $"{p.Quantity} vendido(s)", p.Revenue.ToString("C"), (double)p.Quantity / maxQty));

        Methods.Clear();
        var maxAmount = now.ByMethod.Max(m => m.Amount);
        foreach (var m in now.ByMethod)
            Methods.Add(new BarRow(Labels.Of(m.Method), $"{m.Count} venda(s)", m.Amount.ToString("C"), maxAmount == 0 ? 0 : (double)(m.Amount / maxAmount)));

        Expenses.Clear();
        foreach (var e in store.GetExpenses(from, to)) Expenses.Add(e);
    }

    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Gráfico do período (atual x anterior) e dos últimos 6 meses.</summary>
    private void BuildCharts(DateOnly from, DateOnly to, DateOnly pFrom, DateOnly pTo, decimal revenue, decimal previous)
    {
        var a = store.RevenueSeries(from, to).Select(v => (double)v).ToList();
        var b = store.RevenueSeries(pFrom, pTo).Select(v => (double)v).ToList();
        while (b.Count < a.Count) b.Add(0); // mês com menos dias
        if (b.Count > a.Count) b = b.Take(a.Count).ToList();

        List<string> labels, tips;
        if (from == to)
        {
            // Por hora: mostra só do primeiro ao último horário com venda (no mínimo 8h às 20h)
            var used = Enumerable.Range(0, 24).Where(h => a[h] > 0 || b[h] > 0).ToList();
            var first = Math.Min(used.DefaultIfEmpty(8).Min(), 8);
            var last = Math.Max(used.DefaultIfEmpty(20).Max(), 20);
            a = a.Skip(first).Take(last - first + 1).ToList();
            b = b.Skip(first).Take(last - first + 1).ToList();
            labels = Enumerable.Range(first, a.Count).Select(h => $"{h}h").ToList();
            tips = Enumerable.Range(first, a.Count).Select(h => $"Das {h}h às {h + 1}h").ToList();
            ChartTitle = "Vendas por hora";
        }
        else
        {
            var days = Enumerable.Range(0, a.Count).Select(i => from.AddDays(i)).ToList();
            labels = days.Select(d => a.Count <= 7 ? d.ToString("ddd dd", PtBr) : d.Day.ToString()).ToList();
            tips = days.Select((d, i) => $"{d.ToString("dddd, dd/MM", PtBr)} x {pFrom.AddDays(i):dd/MM}").ToList();
            ChartTitle = "Vendas por dia";
        }
        ChartLegendA = from == to ? from.ToString("dd/MM") : $"{from:dd/MM} a {to:dd/MM}";
        ChartLegendB = pFrom == pTo ? pFrom.ToString("dd/MM") : $"{pFrom:dd/MM} a {pTo:dd/MM}";
        PeriodChart = new ChartData(labels, a, b, "Agora", "Antes", tips);

        var diff = revenue - previous;
        ChartVerdict = (revenue, previous) switch
        {
            (0, 0) => "Sem vendas nos dois períodos ainda.",
            (_, 0) => $"Vendeu {revenue:C}. No período anterior não teve venda.",
            _ when diff > 0 => $"Vendeu {diff:C} a mais que no período anterior. Boa!",
            _ when diff < 0 => $"Vendeu {-diff:C} a menos que no período anterior.",
            _ => "Vendeu igual ao período anterior."
        };

        var months = store.LastMonths(6, DateOnly.FromDateTime(DateTime.Today));
        MonthsChart = new ChartData(
            months.Select(m => m.Month.ToString("MMM", PtBr).TrimEnd('.')).ToList(),
            months.Select(m => (double)m.Revenue).ToList(),
            months.Select(m => (double)m.Expenses).ToList(),
            "Vendido", "Despesas",
            months.Select(m => $"{m.Month.ToString("MMMM 'de' yyyy", PtBr)} · sobrou {(m.Revenue - m.Expenses).ToString("C", PtBr)}").ToList());
    }

    [RelayCommand]
    private void AddExpense()
    {
        if (!decimal.TryParse(ExpenseAmount.Replace("R$", "").Trim(), out var amount))
        {
            Dialogs.Error("Digite o valor da despesa, por exemplo 25,90.");
            return;
        }
        try
        {
            store.AddExpense(DateOnly.FromDateTime(ExpenseDate), ExpenseDescription, ExpenseCategory, amount);
            ExpenseDescription = string.Empty;
            ExpenseAmount = string.Empty;
            Load();
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private void DeleteExpense(Expense e)
    {
        if (!Dialogs.Confirm("Apagar despesa?", $"\"{e.Description}\" de {e.Amount:C} será apagada.", "Apagar", danger: true)) return;
        store.DeleteExpense(e.Id);
        Load();
    }
}
