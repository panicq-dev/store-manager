using System.Windows;
using Microsoft.Win32;
using StoreManager.Core.Data;
using StoreManager.Core.Services;
using StoreManager.Desktop.Converters;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Cadastrar ou editar um produto, com foto.</summary>
public partial class ProductDialog : DialogWindow
{
    private readonly StoreService _store;
    private readonly Product? _product;
    private string? _newPhoto;
    private bool _removePhoto;
    private string? _optionsJson;

    public ProductDialog(StoreService store, Product? product, int? categoryId)
    {
        InitializeComponent();
        _store = store;
        _product = product;
        LoadCategories(product?.CategoryId ?? categoryId);

        if (product is not null)
        {
            TitleText.Text = "Editar produto";
            NameBox.Text = product.Name;
            DescriptionBox.Text = product.Description ?? string.Empty;
            PriceBox.Text = product.Price.ToString("0.00");
            PopularBox.IsChecked = product.Popular;
            ActiveBox.IsChecked = product.Active;
            ShowPhoto(store.PhotoPath(product));
            _optionsJson = product.OptionsJson;
        }
        else ShowPhoto(null);
        ShowOptions();
        Loaded += (_, _) => NameBox.Focus();
    }

    private void LoadCategories(int? select)
    {
        var categories = _store.GetCategories();
        CategoryBox.ItemsSource = categories;
        CategoryBox.SelectedItem = categories.FirstOrDefault(c => c.Id == select) ?? categories.FirstOrDefault();
    }

    private void ShowPhoto(string? path)
    {
        PhotoBrush.ImageSource = new PhotoConverter().Convert(path, typeof(object), "600", null!) as System.Windows.Media.ImageSource;
        RemovePhotoButton.IsEnabled = path is not null;
    }

    private void OnPickPhoto(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Escolha a foto do produto",
            Filter = "Imagens (*.jpg; *.jpeg; *.png; *.webp; *.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp"
        };
        if (dialog.ShowDialog(this) != true) return;
        _newPhoto = dialog.FileName;
        _removePhoto = false;
        ShowPhoto(_newPhoto);
    }

    private void OnRemovePhoto(object sender, RoutedEventArgs e)
    {
        _newPhoto = null;
        _removePhoto = true;
        ShowPhoto(null);
    }

    private void ShowOptions()
    {
        var groups = ProductOptions.Parse(_optionsJson);
        OptionsSummary.Text = groups.Count == 0
            ? "Sem montagem. Use para escolher tamanho, complementos e adicionais na venda (ex.: açaí)."
            : string.Join(" · ", groups.Select(g => $"{g.Name} ({g.Items.Count})"));
        OptionsButtonText.Text = groups.Count == 0 ? "Configurar" : "Editar";
    }

    private void OnOptions(object sender, RoutedEventArgs e)
    {
        var dialog = new ProductOptionsDialog(NameBox.Text, _optionsJson);
        if (dialog.ShowDialog() != true) return;
        _optionsJson = dialog.OptionsJson;
        ShowOptions();
    }

    private void OnNewCategory(object sender, RoutedEventArgs e)
    {
        var name = StoreManager.Desktop.Services.Dialogs.Prompt("Nova categoria", "Nome da categoria", hint: "Ex.: Pastéis");
        if (string.IsNullOrWhiteSpace(name)) return;
        var c = _store.SaveCategory(null, name);
        LoadCategories(c.Id);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!decimal.TryParse(PriceBox.Text.Replace("R$", "").Trim(), out var price))
        {
            ShowError("Digite o preço só com números, por exemplo 13 ou 13,50.");
            return;
        }
        try
        {
            _store.SaveProduct(_product?.Id, NameBox.Text, DescriptionBox.Text, price, (CategoryBox.SelectedItem as Category)?.Id,
                PopularBox.IsChecked == true, ActiveBox.IsChecked == true, _newPhoto, _removePhoto, _optionsJson, keepOptions: false);
            DialogResult = true;
        }
        catch (StoreException ex)
        {
            ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBox.Visibility = Visibility.Visible;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
