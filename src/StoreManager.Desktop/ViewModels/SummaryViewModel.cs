using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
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
