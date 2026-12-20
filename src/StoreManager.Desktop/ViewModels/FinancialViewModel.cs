using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Contas a pagar e a receber: aluguel, energia, fornecedores, salários; com repetição mensal.</summary>
public sealed partial class FinancialViewModel(ApiClient api, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Financeiro";

    public ObservableCollection<FinancialEntryDto> Entries { get; } = [];
    public IReadOnlyList<Option<FinancialEntryType>> Types { get; } = Options.Of<FinancialEntryType>();
    public IReadOnlyList<Option<PaymentMethod>> Methods { get; } = Options.Of<PaymentMethod>().Where(p => p.Value != PaymentMethod.Fiado).ToList();
    public ObservableCollection<string> Categories { get; } = [];

    [ObservableProperty] private DateTime _from = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    [ObservableProperty] private DateTime _to = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1).AddDays(-1);
    [ObservableProperty] private bool _onlyOverdue;
    [ObservableProperty] private decimal _totalIncome;
    [ObservableProperty] private decimal _totalExpense;
    [ObservableProperty] private decimal _pendingExpense;

    [ObservableProperty] private FinancialEntryDto? _selected;
    [ObservableProperty] private bool _editing;
    [ObservableProperty] private Option<FinancialEntryType>? _entryType;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _category = "Outros";
    [ObservableProperty] private decimal _amount;
    [ObservableProperty] private DateTime _dueDate = DateTime.Today;
    [ObservableProperty] private bool _paid;
    [ObservableProperty] private Option<PaymentMethod>? _method;
    [ObservableProperty] private int _repeatMonths = 1;
    [ObservableProperty] private string? _notes;

    public override Task LoadAsync() => RunAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        var q = OnlyOverdue
            ? "/api/financial?overdue=true"
            : $"/api/financial?from={DateOnly.FromDateTime(From):yyyy-MM-dd}&to={DateOnly.FromDateTime(To):yyyy-MM-dd}";
        var list = await api.GetAsync<List<FinancialEntryDto>>(q);
        Entries.Clear();
        foreach (var e in list) Entries.Add(e);
        var active = list.Where(e => e.Status != FinancialEntryStatus.Cancelado).ToList();
        TotalIncome = active.Where(e => e.Type == FinancialEntryType.Receita).Sum(e => e.Amount);
        TotalExpense = active.Where(e => e.Type == FinancialEntryType.Despesa).Sum(e => e.Amount);
        PendingExpense = active.Where(e => e.Type == FinancialEntryType.Despesa && e.Status == FinancialEntryStatus.Pendente).Sum(e => e.Amount);
    }

    [RelayCommand]
    private Task FilterAsync() => RunAsync(LoadCoreAsync);

    partial void OnOnlyOverdueChanged(bool value) => _ = RunAsync(LoadCoreAsync);

    partial void OnEntryTypeChanged(Option<FinancialEntryType>? value)
    {
        Categories.Clear();
        foreach (var c in value?.Value == FinancialEntryType.Receita ? FinancialCategories.Income : FinancialCategories.Expense)
            Categories.Add(c);
        if (!Categories.Contains(Category)) Category = Categories.Last();
    }

    partial void OnSelectedChanged(FinancialEntryDto? value)
    {
        if (value is not null) Fill(value);
    }

    [RelayCommand]
    private void New()
    {
        Selected = null;
        Fill(null);
    }

    private void Fill(FinancialEntryDto? e)
    {
        Editing = true;
        Category = e?.Category ?? "Outros";
        EntryType = Types.First(t => t.Value == (e?.Type ?? FinancialEntryType.Despesa));
        Description = e?.Description ?? string.Empty;
        Category = e?.Category ?? Category;
        Amount = Math.Round(e?.Amount ?? 0, 2);
        DueDate = e?.DueDate.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        Paid = e?.Status == FinancialEntryStatus.Pago;
        Method = Methods.FirstOrDefault(m => m.Value == e?.PaymentMethod) ?? Methods[0];
        RepeatMonths = 1;
        Notes = e?.Notes;
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var request = new FinancialEntryUpsertRequest(EntryType?.Value ?? FinancialEntryType.Despesa, Description, Category, Amount,
            DateOnly.FromDateTime(DueDate), null, Notes, Paid, null, Paid ? Method?.Value : null, Selected is null ? RepeatMonths : 1);
        if (Selected is { } s) await api.PutAsync<FinancialEntryDto>($"/api/financial/{s.Id}", request);
        else await api.PostAsync<List<FinancialEntryDto>>("/api/financial", request);
        Editing = false;
        await LoadCoreAsync();
    }, "Lançamento salvo.");

    [RelayCommand]
    private Task PayAsync(FinancialEntryDto entry) => RunAsync(async () =>
    {
        await api.PostAsync<FinancialEntryDto>($"/api/financial/{entry.Id}/pay", new FinancialPayRequest(null, entry.PaymentMethod));
        await LoadCoreAsync();
    }, "Marcado como pago.");

    [RelayCommand]
    private async Task CancelEntryAsync()
    {
        if (Selected is not { } s || !Dialogs.Confirm($"Cancelar \"{s.Description}\"?")) return;
        await RunAsync(async () =>
        {
            await api.SendAsync(System.Net.Http.HttpMethod.Delete, $"/api/financial/{s.Id}");
            Editing = false;
            await LoadCoreAsync();
        });
    }
}
