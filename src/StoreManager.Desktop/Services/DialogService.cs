using System.Windows;

namespace StoreManager.Desktop.Services;

/// <summary>Mensagens e confirmações. Mantém os ViewModels sem dependência direta de janelas.</summary>
public interface IDialogService
{
    void Info(string message, string title = "Store Manager");
    void Error(string message, string title = "Atenção");
    bool Confirm(string message, string title = "Confirmar");
    string? Prompt(string message, string title, string initial = "");
    T? ShowDialog<T>(Func<Window> factory, Func<Window, T?> result);
}

public sealed class DialogService : IDialogService
{
    private static Window? Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                                    ?? Application.Current?.MainWindow;

    public void Info(string message, string title = "Store Manager") =>
        Show(() => MessageBox.Show(OwnerOrNull(), message, title, MessageBoxButton.OK, MessageBoxImage.Information));

    public void Error(string message, string title = "Atenção") =>
        Show(() => MessageBox.Show(OwnerOrNull(), message, title, MessageBoxButton.OK, MessageBoxImage.Warning));

    public bool Confirm(string message, string title = "Confirmar") =>
        MessageBox.Show(OwnerOrNull(), message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public string? Prompt(string message, string title, string initial = "")
    {
        var dialog = new Views.Dialogs.PromptDialog(message, initial) { Title = title, Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    public T? ShowDialog<T>(Func<Window> factory, Func<Window, T?> result)
    {
        var window = factory();
        window.Owner = Owner;
        return window.ShowDialog() == true ? result(window) : default;
    }

    private static Window OwnerOrNull() => Owner!;

    private static void Show(Action action)
    {
        if (Application.Current?.Dispatcher.CheckAccess() == false) Application.Current.Dispatcher.Invoke(action);
        else action();
    }
}
