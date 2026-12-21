using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using StoreManager.Core.Data;
using StoreManager.Desktop.ViewModels;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Configura como o produto é montado (grupos de escolhas com preços).</summary>
public partial class ProductOptionsDialog : DialogWindow
{
    private readonly ObservableCollection<EditGroup> _groups = [];

    public ProductOptionsDialog(string productName, string? optionsJson)
    {
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(productName)) TitleText.Text = $"Como montar: {productName.Trim()}";
        Load(ProductOptions.Parse(optionsJson));
        GroupsList.ItemsSource = _groups;
        _groups.CollectionChanged += (_, _) => UpdateEmpty();
        UpdateEmpty();
    }

    /// <summary>Resultado: JSON da montagem, ou null se ficou sem nenhum grupo.</summary>
    public string? OptionsJson { get; private set; }

    private void Load(IEnumerable<OptionGroup> groups)
    {
        _groups.Clear();
        foreach (var g in groups) _groups.Add(EditGroup.From(g));
    }

    private void UpdateEmpty() => EmptyState.Visibility = _groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private bool ReplaceAll() =>
        _groups.Count == 0 || StoreManager.Desktop.Services.Dialogs.Confirm("Trocar pela montagem do modelo?",
            "Os grupos que estão aqui vão ser trocados pelos do modelo. Depois dá para mudar nomes e preços.", "Usar modelo");

    private void OnAcai(object sender, RoutedEventArgs e)
    {
        if (ReplaceAll()) Load(ProductOptions.AcaiTemplate());
    }

    private void OnPastel(object sender, RoutedEventArgs e)
    {
        if (ReplaceAll()) Load(ProductOptions.PastelTemplate());
    }

    private void OnClearAll(object sender, RoutedEventArgs e)
    {
        if (_groups.Count > 0 && StoreManager.Desktop.Services.Dialogs.Confirm("Apagar toda a montagem?",
                "O produto volta a ser vendido direto, sem escolhas.", "Apagar", danger: true))
            _groups.Clear();
    }

    private void OnAddGroup(object sender, RoutedEventArgs e)
    {
        var group = new EditGroup();
        group.Items.Add(new EditItem());
        group.Items.Add(new EditItem());
        _groups.Add(group);
        Dispatcher.BeginInvoke(() => Scroller.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnRemoveGroup(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is EditGroup group) _groups.Remove(group);
    }

    private void OnAddItem(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is EditGroup group) group.Items.Add(new EditItem());
    }

    private void OnRemoveItem(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not EditItem item) return;
        _groups.FirstOrDefault(g => g.Items.Contains(item))?.Items.Remove(item);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var result = new List<OptionGroup>();
        foreach (var g in _groups)
        {
            var group = g.ToGroup(out var problem);
            if (problem is not null)
            {
                ErrorText.Text = problem;
                ErrorBox.Visibility = Visibility.Visible;
                return;
            }
            result.Add(group);
        }
        OptionsJson = ProductOptions.Serialize(result);
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
