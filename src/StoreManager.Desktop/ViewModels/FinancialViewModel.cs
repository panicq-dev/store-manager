using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class FinancialViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Financial";
}
