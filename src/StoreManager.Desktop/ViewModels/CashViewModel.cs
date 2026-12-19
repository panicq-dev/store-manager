using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Contracts;
using StoreManager.Desktop.Services;
using StoreManager.Domain.Enums;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Abertura, sangria, suprimento e fechamento do caixa com conferência.</summary>
public sealed partial class CashViewModel(ApiClient api, PrinterService printer, SessionService session, IDialogService dialogs)
    : PageViewModel(dialogs)
{
    public override string Title => "Caixa";

    [ObservableProperty] private CashSessionDto? _current;
    [ObservableProperty] private decimal _openingAmount;
    [ObservableProperty] private decimal _movementAmount;
    [ObservableProperty] private string? _movementReason;
    [ObservableProperty] private decimal _countedAmount;
    [ObservableProperty] private string? _closingNotes;
    [ObservableProperty] private CashSessionDto? _lastClosed;

    public ObservableCollection<CashSessionDto> History { get; } = [];
    public bool IsOpen => Current is not null;
    public bool IsManager => session.IsManager;

    partial void OnCurrentChanged(CashSessionDto? value) => OnPropertyChanged(nameof(IsOpen));

    public override Task LoadAsync() => RunAsync(async () =>
    {
        Current = await api.GetOrDefaultAsync<CashSessionDto>("/api/cash/current");
        History.Clear();
        if (session.IsManager)
            foreach (var s in await api.GetAsync<List<CashSessionDto>>("/api/cash/sessions"))
                if (s.Status == CashSessionStatus.Fechado) History.Add(s);
    });

    [RelayCommand]
    private Task OpenAsync() => RunAsync(async () =>
    {
        Current = await api.PostAsync<CashSessionDto>("/api/cash/open", new CashOpenRequest(OpeningAmount));
    }, "Caixa aberto.");

    [RelayCommand]
    private Task SangriaAsync() => MovementAsync(CashMovementType.Sangria);

    [RelayCommand]
    private Task SuprimentoAsync() => MovementAsync(CashMovementType.Suprimento);

    private Task MovementAsync(CashMovementType type)
    {
        if (string.IsNullOrWhiteSpace(MovementReason))
        {
            Dialogs.Error("Informe o motivo.");
            return Task.CompletedTask;
        }
        return RunAsync(async () =>
        {
            Current = await api.PostAsync<CashSessionDto>("/api/cash/movements", new CashMovementRequest(type, MovementAmount, MovementReason!));
            MovementAmount = 0;
            MovementReason = null;
            if (printer.HasReceiptPrinter) await printer.OpenDrawerAsync();
        }, $"{Converters.Labels.Of(type)} registrada.");
    }

    [RelayCommand]
    private async Task CloseAsync()
    {
        if (Current is null) return;
        if (!Dialogs.Confirm($"Fechar o caixa com {CountedAmount:C} contados na gaveta?")) return;
        await RunAsync(async () =>
        {
            var closed = await api.PostAsync<CashSessionDto>("/api/cash/close", new CashCloseRequest(CountedAmount, ClosingNotes));
            LastClosed = closed;
            Current = null;
            CountedAmount = 0;
            ClosingNotes = null;
            if (printer.HasReceiptPrinter) await printer.PrintCashReportAsync(closed);
            await LoadAsync();
            var diff = closed.Difference ?? 0;
            Dialogs.Info(diff == 0
                ? "Caixa fechado sem diferença."
                : $"Caixa fechado com diferença de {diff:C} ({(diff > 0 ? "sobra" : "falta")}).");
        });
    }

    [RelayCommand]
    private Task PrintPartialAsync() => Current is null
        ? Task.CompletedTask
        : RunAsync(() => printer.PrintCashReportAsync(Current), "Parcial impressa.");

    [RelayCommand]
    private Task ReprintAsync(CashSessionDto session) => RunAsync(() => printer.PrintCashReportAsync(session), "Relatório impresso.");
}
