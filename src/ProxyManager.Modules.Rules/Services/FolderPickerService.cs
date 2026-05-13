using Microsoft.Win32;

namespace ProxyManager.Modules.Rules.Services;

public sealed class FolderPickerService : IFolderPickerService
{
    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择应用目录"
        };

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
