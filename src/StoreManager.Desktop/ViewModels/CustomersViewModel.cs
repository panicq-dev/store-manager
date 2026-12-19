using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class CustomersViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Customers";
}
