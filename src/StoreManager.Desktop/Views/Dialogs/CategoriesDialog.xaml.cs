using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

public partial class CategoriesDialog : DialogWindow
{
    private readonly StoreService _store;

    public CategoriesDialog(StoreService store)
    {
        InitializeComponent();
        _store = store;
        Reload();
        Loaded += (_, _) => NewBox.Focus();
    }

    private void Reload() => List.ItemsSource = _store.GetCategories();

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NewBox.Text)) return;
        _store.SaveCategory(null, NewBox.Text);
        NewBox.Clear();
        Reload();
    }

    private void OnNewKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnAdd(sender, e);
    }

    private void OnRename(object sender, RoutedEventArgs e)
    {
        var c = (Category)((Button)sender).Tag;
        var name = StoreManager.Desktop.Services.Dialogs.Prompt("Renomear categoria", "Novo nome", c.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        _store.SaveCategory(c.Id, name);
        Reload();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var c = (Category)((Button)sender).Tag;
        if (!StoreManager.Desktop.Services.Dialogs.Confirm($"Apagar \"{c.Name}\"?", "Os produtos dessa categoria não são apagados: ficam sem categoria.", "Apagar", danger: true))
            return;
        _store.DeleteCategory(c.Id);
        Reload();
    }

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = true;
}
