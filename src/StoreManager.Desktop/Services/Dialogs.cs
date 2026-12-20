using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using StoreManager.Desktop.Views.Dialogs;
using Wpf.Ui.Controls;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = System.Windows.Controls.TextBox;

namespace StoreManager.Desktop.Services;

/// <summary>Avisos, confirmações e perguntas simples, no visual do app.</summary>
public static class Dialogs
{
    public static void Error(string message) => Show("Ops!", message, "Entendi", null, SymbolRegular.ErrorCircle24, "Danger");

    public static void Info(string title, string message) => Show(title, message, "OK", null, SymbolRegular.CheckmarkCircle24, "Success");

    public static bool Confirm(string title, string message, string yes, bool danger = false) =>
        Show(title, message, yes, "Voltar", danger ? SymbolRegular.Warning24 : SymbolRegular.QuestionCircle24, danger ? "Danger" : "PrimaryText");

    /// <summary>Pede um texto. Retorna null se a pessoa cancelar.</summary>
    public static string? Prompt(string title, string label, string? initial = null, string? hint = null)
    {
        var box = new TextBox { Text = initial ?? string.Empty, Tag = hint ?? string.Empty };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Field");
        var body = new StackPanel();
        body.Children.Add(Title(title));
        var lbl = new TextBlock { Text = label };
        lbl.SetResourceReference(FrameworkElement.StyleProperty, "Label");
        body.Children.Add(lbl);
        body.Children.Add(box);
        var ok = Run(body, "Salvar", "Cancelar", false, () => box.Focus(), box);
        return ok ? box.Text.Trim() : null;
    }

    private static bool Show(string title, string message, string yes, string? no, SymbolRegular icon, string iconBrush)
    {
        var body = new StackPanel();
        var symbol = new SymbolIcon { Symbol = icon, FontSize = 40, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        symbol.SetResourceReference(Control.ForegroundProperty, iconBrush);
        body.Children.Add(symbol);
        body.Children.Add(Title(title));
        var text = new TextBlock { Text = message, Margin = new Thickness(0, 8, 0, 0), FontSize = 15 };
        text.SetResourceReference(FrameworkElement.StyleProperty, "Body");
        body.Children.Add(text);
        return Run(body, yes, no, iconBrush == "Danger" && no is not null, null, null);
    }

    private static TextBlock Title(string title)
    {
        var t = new TextBlock { Text = title, FontSize = 22, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(FrameworkElement.StyleProperty, "H2");
        t.FontSize = 22;
        return t;
    }

    private static bool Run(StackPanel body, string yes, string? no, bool danger, Action? onShown, TextBox? enterSubmits)
    {
        var window = new DialogWindow();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        if (no is not null)
        {
            var cancel = new Button { Content = no, Margin = new Thickness(0, 0, 10, 0), MinWidth = 110, IsCancel = true };
            cancel.SetResourceReference(FrameworkElement.StyleProperty, "BaseButton");
            cancel.Click += (_, _) => window.DialogResult = false;
            buttons.Children.Add(cancel);
        }
        var confirm = new Button { Content = yes, MinWidth = 130, IsDefault = true };
        confirm.SetResourceReference(FrameworkElement.StyleProperty, danger ? "DangerButton" : "PrimaryButton");
        confirm.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(confirm);
        body.Children.Add(buttons);

        var card = new Border { Width = 440, Child = body };
        card.SetResourceReference(FrameworkElement.StyleProperty, "DialogCard");
        window.Content = card;
        if (enterSubmits is not null)
            enterSubmits.KeyDown += (_, e) => { if (e.Key == Key.Enter) window.DialogResult = true; };
        window.Loaded += (_, _) => (onShown ?? (() => confirm.Focus()))();
        return window.ShowDialog() == true;
    }
}
