using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Clientes: cadastro para delivery, histórico, pontos de fidelidade e contas no fiado.</summary>
public sealed partial class CustomersViewModel(ApiClient api, SessionService session, IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Clientes";

    public ObservableCollection<CustomerDto> Customers { get; } = [];
    public ObservableCollection<OrderDto> History { get; } = [];
    public IReadOnlyList<Option<PaymentMethod>> SettleMethods { get; } = Options.Of<PaymentMethod>().Where(p => p.Value != PaymentMethod.Fiado).ToList();
    public bool CanSettle => session.IsCashier;

    [ObservableProperty] private string? _search;
    [ObservableProperty] private bool _onlyWithBalance;
    [ObservableProperty] private CustomerDto? _selected;
    [ObservableProperty] private bool _editing;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _document;
    [ObservableProperty] private string? _address;
    [ObservableProperty] private string? _neighborhood;
    [ObservableProperty] private string? _addressReference;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private DateTime? _birthDate;
    [ObservableProperty] private decimal _settleAmount;
    [ObservableProperty] private Option<PaymentMethod>? _settleMethod;

    public override Task LoadAsync() => RunAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        var q = $"/api/customers?withBalance={OnlyWithBalance.ToString().ToLowerInvariant()}";
        if (!string.IsNullOrWhiteSpace(Search)) q += $"&search={Uri.EscapeDataString(Search)}";
        var list = await api.GetAsync<List<CustomerDto>>(q);
        Customers.Clear();
        foreach (var c in list) Customers.Add(c);
        SettleMethod ??= SettleMethods[0];
    }

    [RelayCommand]
    private Task SearchAsync() => RunAsync(LoadCoreAsync);

    partial void OnOnlyWithBalanceChanged(bool value) => _ = RunAsync(LoadCoreAsync);

    partial void OnSelectedChanged(CustomerDto? value)
    {
        if (value is null) return;
        Fill(value);
        _ = LoadHistoryAsync(value.Id);
    }

    private async Task LoadHistoryAsync(Guid id)
    {
        try
        {
            var orders = await api.GetAsync<List<OrderDto>>($"/api/customers/{id}/orders");
            History.Clear();
            foreach (var o in orders) History.Add(o);
        }
        catch (Exception ex) when (ex is ApiException or OfflineException)
        {
            ShowStatus(ex.Message, error: true);
        }
    }

    [RelayCommand]
    private void New()
    {
        Selected = null;
        History.Clear();
        Fill(null);
    }

    private void Fill(CustomerDto? c)
    {
        Editing = true;
        Name = c?.Name ?? string.Empty;
        Phone = c?.Phone;
        Document = c?.Document;
        Address = c?.Address;
        Neighborhood = c?.Neighborhood;
        AddressReference = c?.AddressReference;
        Notes = c?.Notes;
        BirthDate = c?.BirthDate?.ToDateTime(TimeOnly.MinValue);
        SettleAmount = c?.Balance ?? 0;
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var request = new CustomerUpsertRequest(Name, Phone, Document, Address, Neighborhood, AddressReference, Notes,
            BirthDate is { } b ? DateOnly.FromDateTime(b) : null);
        var saved = Selected is { } c
            ? await api.PutAsync<CustomerDto>($"/api/customers/{c.Id}", request)
            : await api.PostAsync<CustomerDto>("/api/customers", request);
        await LoadCoreAsync();
        Selected = Customers.FirstOrDefault(x => x.Id == saved.Id);
    }, "Cliente salvo.");

    [RelayCommand]
    private Task SettleAsync()
    {
        if (Selected is not { } c) return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var updated = await api.PostAsync<CustomerDto>($"/api/customers/{c.Id}/settle",
                new CustomerSettleRequest(SettleAmount, SettleMethod?.Value ?? PaymentMethod.Dinheiro));
            await LoadCoreAsync();
            Selected = Customers.FirstOrDefault(x => x.Id == updated.Id);
        }, "Pagamento do fiado registrado.");
    }
}
