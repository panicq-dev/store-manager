using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class ReportsViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Reports";
}
