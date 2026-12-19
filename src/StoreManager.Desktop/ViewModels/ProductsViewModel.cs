using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class ProductsViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Products";
}
