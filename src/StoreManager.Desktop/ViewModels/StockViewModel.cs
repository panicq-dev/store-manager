using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class StockViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Stock";
}
