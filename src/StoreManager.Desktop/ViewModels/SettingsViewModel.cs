using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class SettingsViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Settings";
}
