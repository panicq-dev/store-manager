using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

public sealed record KitchenItemAction(Guid OrderId, OrderItemDto Item);

/// <summary>Painel da cozinha (KDS): pedidos em fila, atualização automática e marcação de preparo/pronto.</summary>
public sealed partial class KitchenViewModel : PageViewModel
{
    private readonly ApiClient _api;
    private readonly DispatcherTimer _timer;

    public KitchenViewModel(ApiClient api, IDialogService dialogs) : base(dialogs)
    {
        _api = api;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _timer.Tick += async (_, _) => await LoadSilentAsync();
    }

    public override string Title => "Cozinha";

    public ObservableCollection<KitchenTicketDto> Tickets { get; } = [];
    public IReadOnlyList<Option<PrintSector?>> Sectors { get; } =
        [new(null, "Todos os setores"), new(PrintSector.Cozinha, "Cozinha"), new(PrintSector.Bar, "Bar")];

    [ObservableProperty] private Option<PrintSector?>? _selectedSector;
    [ObservableProperty] private DateTime _lastUpdate;

    partial void OnSelectedSectorChanged(Option<PrintSector?>? value) => _ = LoadSilentAsync();

    public override async Task LoadAsync()
    {
        SelectedSector ??= Sectors[0];
        await RunAsync(FetchAsync);
        _timer.Start();
    }

    public override void OnLeave() => _timer.Stop();

    private async Task LoadSilentAsync()
    {
        try
        {
            await FetchAsync();
        }
        catch (Exception ex) when (ex is ApiException or OfflineException)
        {
            ShowStatus(ex.Message, error: true);
        }
    }

    private async Task FetchAsync()
    {
        var sector = SelectedSector?.Value is { } s ? $"?sector={s}" : string.Empty;
        var tickets = await _api.GetAsync<List<KitchenTicketDto>>("/api/kitchen" + sector);
        Tickets.Clear();
        foreach (var t in tickets) Tickets.Add(t);
        LastUpdate = DateTime.Now;
        if (StatusIsError) StatusMessage = null;
    }

    [RelayCommand]
    private Task StartItemAsync(OrderItemDto item) => SetAsync(item, OrderItemStatus.EmPreparo);

    [RelayCommand]
    private Task ReadyItemAsync(OrderItemDto item) => SetAsync(item, OrderItemStatus.Pronto);

    [RelayCommand]
    private Task ReadyTicketAsync(KitchenTicketDto ticket) => RunAsync(async () =>
    {
        foreach (var item in ticket.Items)
            await _api.SendAsync(System.Net.Http.HttpMethod.Patch, $"/api/kitchen/items/{item.Id}", new KitchenItemStatusRequest(OrderItemStatus.Pronto));
        await FetchAsync();
    });

    private Task SetAsync(OrderItemDto item, OrderItemStatus status) => RunAsync(async () =>
    {
        await _api.SendAsync(System.Net.Http.HttpMethod.Patch, $"/api/kitchen/items/{item.Id}", new KitchenItemStatusRequest(status));
        await FetchAsync();
    });
}
