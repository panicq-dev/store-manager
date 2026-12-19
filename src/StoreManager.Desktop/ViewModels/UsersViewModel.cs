using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.ViewModels;

public sealed partial class UsersViewModel(IDialogService dialogs) : PageViewModel(dialogs)
{
    public override string Title => "Users";
}
