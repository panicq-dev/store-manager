using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed record MovementRow(CashMovement Movement)
{
    public string Time => Movement.CreatedAt.ToString("HH:mm");
    public bool IsWithdraw => Movement.Kind == CashMovementKind.Sangria;
    public string Kind => IsWithdraw ? "Tirou" : "Colocou";
    public string Amount => (IsWithdraw ? "- " : "+ ") + Movement.Amount.ToString("C");
    public string Reason => Movement.Reason;
    public string? User => Movement.UserName;
}

public sealed record ClosedCashRow(CashSession Cash)
{
    public string Day => Cash.OpenedAt.ToString("ddd, dd/MM");
    public string Hours => $"{Cash.OpenedAt:HH:mm} às {Cash.ClosedAt:HH:mm}";
    public string People => Cash.OpenedBy == Cash.ClosedBy ? Cash.OpenedBy ?? "" : $"{Cash.OpenedBy} / {Cash.ClosedBy}";
    public decimal Sales => Cash.SalesTotal;
    public decimal Expected => Cash.ExpectedCash;
    public decimal Counted => Cash.CountedCash;
    public string Difference => Cash.Difference switch
    {
        0 => "Bateu",
        > 0 => $"Sobrou {Cash.Difference:C}",
        _ => $"Faltou {-Cash.Difference:C}"
    };
    /// <summary>"ok", "sobra" ou "falta" (para a cor).</summary>
    public string State => Cash.Difference switch { 0 => "ok", > 0 => "sobra", _ => "falta" };
}

/// <summary>Abertura, sangria/suprimento e fechamento do caixa.</summary>
public sealed partial class CashViewModel(StoreService store, Session session, MainViewModel main) : ObservableObject, IPage
{
    public ObservableCollection<MovementRow> Movements { get; } = [];
    public ObservableCollection<ClosedCashRow> History { get; } = [];

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private CashReportData? _report;
    [ObservableProperty] private string _openedText = string.Empty;
    [ObservableProperty] private string _openingInput = string.Empty;
    [ObservableProperty] private string _countedInput = string.Empty;
    [ObservableProperty] private string _notesInput = string.Empty;
    [ObservableProperty] private string _differenceText = "Conte o dinheiro da gaveta e digite acima.";
    [ObservableProperty] private string _differenceState = "neutro";

    partial void OnCountedInputChanged(string value) => UpdateDifference();

    public void Load()
    {
        var cash = store.GetOpenCash();
        IsOpen = cash is not null;
        Movements.Clear();
        if (cash is not null)
        {
            Report = store.CashReport(cash);
            OpenedText = $"Aberto {(cash.OpenedAt.Date == DateTime.Today ? "hoje" : cash.OpenedAt.ToString("dd/MM"))} às {cash.OpenedAt:HH:mm}" +
                         (cash.OpenedBy is null ? string.Empty : $" por {cash.OpenedBy}");
            foreach (var m in Report.Movements.OrderByDescending(m => m.CreatedAt)) Movements.Add(new MovementRow(m));
        }
        else Report = null;
        History.Clear();
        foreach (var c in store.GetClosedCash()) History.Add(new ClosedCashRow(c));
        UpdateDifference();
        main.RefreshCash();
    }

    private static decimal? Parse(string text)
    {
        var t = text.Replace("R$", "").Trim();
        if (t.Length == 0) return null;
        return decimal.TryParse(t, out var v) && v >= 0 ? v : -1;
    }

    private void UpdateDifference()
    {
        var counted = Parse(CountedInput);
        if (Report is null || counted is null) { DifferenceText = "Conte o dinheiro da gaveta e digite acima."; DifferenceState = "neutro"; return; }
        if (counted < 0) { DifferenceText = "Digite só números, por exemplo 250 ou 250,50."; DifferenceState = "neutro"; return; }
        var diff = counted.Value - Report.ExpectedCash;
        (DifferenceText, DifferenceState) = diff switch
        {
            0 => ("Bateu certinho!", "ok"),
            > 0 => ($"Está sobrando {diff:C}", "sobra"),
            _ => ($"Está faltando {-diff:C}", "falta")
        };
    }

    [RelayCommand]
    private void OpenCash()
    {
        var amount = Parse(OpeningInput) ?? 0;
        if (amount < 0) { Dialogs.Error("Digite o troco só com números, por exemplo 100 ou 50,00."); return; }
        try
        {
            store.OpenCash(amount, session.User?.Name);
            OpeningInput = string.Empty;
            Load();
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private void Supply() => Move(CashMovementKind.Suprimento, "Colocar dinheiro na gaveta", "Ex.: reforço de troco");

    [RelayCommand]
    private void Withdraw() => Move(CashMovementKind.Sangria, "Tirar dinheiro da gaveta", "Ex.: pagar o gelo, depósito no banco");

    private void Move(CashMovementKind kind, string title, string reasonHint)
    {
        var amountText = Dialogs.Prompt(title, "Quanto, em reais?", hint: "Ex.: 50,00");
        if (amountText is null) return;
        var amount = Parse(amountText);
        if (amount is null or <= 0) { Dialogs.Error("Digite um valor maior que zero, por exemplo 50."); return; }
        var reason = Dialogs.Prompt(title, "Motivo (opcional)", hint: reasonHint);
        if (reason is null) return;
        try
        {
            store.AddCashMovement(kind, amount.Value, reason, session.User?.Name);
            Load();
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }

    [RelayCommand]
    private void CloseCash()
    {
        var counted = Parse(CountedInput);
        if (counted is null or < 0) { Dialogs.Error("Conte o dinheiro da gaveta e digite o valor antes de fechar."); return; }
        if (main.OpenOrders > 0 &&
            !Dialogs.Confirm("Ainda há pedidos em aberto", $"{main.OpenOrders} pedido(s) ainda não foram pagos. Fechar o caixa mesmo assim?", "Fechar mesmo assim"))
            return;
        if (!Dialogs.Confirm("Fechar o caixa?", $"{DifferenceText}. Depois de fechar, as próximas vendas pedem um caixa novo.", "Fechar caixa"))
            return;
        try
        {
            var cash = store.CloseCash(counted.Value, NotesInput, session.User?.Name);
            CountedInput = NotesInput = string.Empty;
            Load();
            Dialogs.Info("Caixa fechado!",
                $"Vendas do turno: {cash.SalesTotal:C}\nDeveria ter na gaveta: {cash.ExpectedCash:C}\nContado: {cash.CountedCash:C}\n{new ClosedCashRow(cash).Difference}");
        }
        catch (StoreException ex) { Dialogs.Error(ex.Message); }
    }
}
