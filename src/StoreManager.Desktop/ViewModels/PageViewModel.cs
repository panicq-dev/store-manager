using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

/// <summary>Base das telas: carregamento assíncrono, indicador de ocupado e tratamento de erros.</summary>
public abstract partial class PageViewModel(IDialogService dialogs) : ObservableObject
{
    protected IDialogService Dialogs { get; } = dialogs;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private bool _statusIsError;

    private int _statusVersion;
    private readonly AsyncLocal<bool> _inside = new();

    /// <summary>Mostra um aviso grande no topo da tela. Avisos de sucesso somem sozinhos depois de alguns segundos.</summary>
    protected void ShowStatus(string? message, bool error = false)
    {
        StatusIsError = error;
        StatusMessage = message;
    }

    partial void OnStatusMessageChanged(string? value)
    {
        var version = ++_statusVersion;
        if (value is null) return;
        if (StatusIsError) return;
        _ = Task.Delay(TimeSpan.FromSeconds(15)).ContinueWith(_ =>
        {
            if (version == _statusVersion) StatusMessage = null;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    [RelayCommand]
    private void DismissStatus() => StatusMessage = null;

    public abstract string Title { get; }

    /// <summary>Chamado ao abrir a tela.</summary>
    public virtual Task LoadAsync() => Task.CompletedTask;

    /// <summary>Chamado ao sair da tela (ex.: parar timers).</summary>
    public virtual void OnLeave() { }

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(LoadAsync);

    /// <summary>Executa uma ação mostrando erros de forma amigável. Retorna false se falhou.</summary>
    protected async Task<bool> RunAsync(Func<Task> action, string? successMessage = null)
    {
        // Chamado de dentro de outro RunAsync (ex.: salvar e depois recarregar a lista):
        // executa direto e deixa o de fora cuidar dos erros e do indicador de ocupado.
        if (_inside.Value)
        {
            await action();
            if (successMessage is not null) ShowStatus(successMessage);
            return true;
        }
        if (IsBusy) return false;
        IsBusy = true;
        _inside.Value = true;
        try
        {
            await action();
            if (successMessage is not null) ShowStatus(successMessage);
            return true;
        }
        catch (OfflineException)
        {
            Dialogs.Error("Sem conexão com o servidor. Verifique a internet e tente de novo.");
        }
        catch (ApiException ex)
        {
            Dialogs.Error(ex.Message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or System.Net.Sockets.SocketException or StoreManager.Domain.Common.DomainException)
        {
            Dialogs.Error(ex.Message);
        }
        finally
        {
            _inside.Value = false;
            IsBusy = false;
        }
        return false;
    }
}

/// <summary>Opção para ComboBox com rótulo amigável.</summary>
public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public static class Options
{
    public static IReadOnlyList<Option<T>> Of<T>() where T : struct, Enum =>
        Enum.GetValues<T>().Select(v => new Option<T>(v, Labels.Of(v))).ToList();
}
