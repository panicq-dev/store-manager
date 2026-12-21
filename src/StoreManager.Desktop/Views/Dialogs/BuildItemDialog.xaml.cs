using System.Windows;
using System.Windows.Controls;
using StoreManager.Core.Data;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.ViewModels;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>
/// Montar o produto na hora da venda: toca nas opções (tamanho, complementos, adicionais),
/// vê o preço mudar na hora, escreve uma observação e adiciona ao pedido.
/// </summary>
public partial class BuildItemDialog : DialogWindow
{
    private readonly Product _product;
    private readonly List<BuildGroup> _groups;
    private int _quantity = 1;

    public BuildItemDialog(Product product, string? photo)
    {
        InitializeComponent();
        _product = product;
        _groups = ProductOptions.Parse(product.OptionsJson).Select(g => new BuildGroup(g, product.Price)).ToList();
        GroupsList.ItemsSource = _groups;
        NameText.Text = product.Name;
        BaseText.Text = $"A partir de {product.Price:C}" + (string.IsNullOrWhiteSpace(product.Description) ? "" : $" · {product.Description}");
        PhotoBrush.ImageSource = new PhotoConverter().Convert(photo, typeof(object), "200", null!) as System.Windows.Media.ImageSource;
        Update();
    }

    /// <summary>Preço de uma unidade já montada.</summary>
    public decimal UnitPrice { get; private set; }
    public int Quantity => _quantity;
    /// <summary>Resumo das escolhas. Ex.: "500 ml · Granola, Banana · Nutella".</summary>
    public string? Options { get; private set; }
    public string? Notes => string.IsNullOrWhiteSpace(NotesBox.Text) ? null : NotesBox.Text.Trim();

    private List<IReadOnlyList<int>> Chosen() => _groups.Select(g => (IReadOnlyList<int>)g.Chosen.ToList()).ToList();

    private void Update()
    {
        var sources = _groups.Select(g => g.Source).ToList();
        var chosen = Chosen();
        UnitPrice = _product.Price + ProductOptions.Extra(sources, chosen);
        var described = ProductOptions.Describe(sources, chosen);
        Options = described.Length == 0 ? null : described;
        SummaryText.Text = Options is null ? "Toque nas opções acima para montar." : $"Montado: {Options}";
        SummaryText.Foreground = (System.Windows.Media.Brush)FindResource(Options is null ? "Muted" : "Ink");
        QuantityText.Text = _quantity.ToString();
        TotalText.Text = (UnitPrice * _quantity).ToString("C");
        AddLabel.Text = _quantity > 1 ? $"Adicionar {_quantity} ao pedido" : "Adicionar ao pedido";
        ErrorBox.Visibility = Visibility.Collapsed;
    }

    private void OnChoice(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not BuildChoice choice || !choice.CanChoose) return;
        choice.Group.Toggle(choice);
        Update();
    }

    private void OnLess(object sender, RoutedEventArgs e)
    {
        if (_quantity > 1) _quantity--;
        Update();
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        _quantity++;
        Update();
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var problem = ProductOptions.Problem(_groups.Select(g => g.Source).ToList(), Chosen());
        if (problem is not null)
        {
            ErrorText.Text = problem;
            ErrorBox.Visibility = Visibility.Visible;
            // Leva a tela até o grupo que falta.
            var missing = _groups.FindIndex(g => g.IsMissing);
            if (missing >= 0 && GroupsList.ItemContainerGenerator.ContainerFromIndex(missing) is FrameworkElement el)
                el.BringIntoView();
            return;
        }
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
