using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;
using StoreManager.Desktop.Views.Dialogs;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class ProductsViewModel(StoreService store) : ObservableObject, IPage
{
    private List<ProductCard> _all = [];

    public ObservableCollection<CategoryFilter> Categories { get; } = [];
    public ObservableCollection<ProductCard> Visible { get; } = [];

    [ObservableProperty] private CategoryFilter? _category;
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private int _total;

    partial void OnCategoryChanged(CategoryFilter? value) => Filter();
    partial void OnSearchChanged(string value) => Filter();

    public void Load()
    {
        _all = store.GetProducts(includeInactive: true).Select(p => new ProductCard(p, store.PhotoPath(p))).ToList();
        Total = _all.Count;
        var selected = Category?.Id;
        Categories.Clear();
        Categories.Add(new CategoryFilter(null, "Todos"));
        foreach (var c in store.GetCategories()) Categories.Add(new CategoryFilter(c.Id, c.Name));
        Category = Categories.FirstOrDefault(c => c.Id == selected) ?? Categories[0];
        Filter();
    }

    private void Filter()
    {
        var term = Search.Trim();
        Visible.Clear();
        foreach (var p in _all.Where(p =>
                     (Category?.Id is null || p.Product.CategoryId == Category.Id) &&
                     (term.Length == 0 || p.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))))
            Visible.Add(p);
    }

    [RelayCommand]
    private void New()
    {
        if (new ProductDialog(store, null, Category?.Id).ShowDialog() == true) Load();
    }

    [RelayCommand]
    private void Edit(ProductCard card)
    {
        if (new ProductDialog(store, card.Product, null).ShowDialog() == true) Load();
    }

    [RelayCommand]
    private void ManageCategories()
    {
        new CategoriesDialog(store).ShowDialog();
        Load();
    }

    [RelayCommand]
    private void SeedDemo()
    {
        DemoData.Seed(store);
        Load();
    }
}
