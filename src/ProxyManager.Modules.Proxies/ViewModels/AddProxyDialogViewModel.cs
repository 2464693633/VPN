using Prism.Mvvm;
using Prism.Dialogs;

namespace ProxyManager.Modules.Proxies.ViewModels;

public sealed class AddProxyDialogViewModel : BindableBase, IDialogAware
{
    private string _proxyText = "";

    public string ProxyText
    {
        get => _proxyText;
        set => SetProperty(ref _proxyText, value);
    }

    public DialogCloseListener RequestClose { get; }

    public bool CanCloseDialog() => true;

    public void OnDialogClosed()
    {
    }

    public void OnDialogOpened(IDialogParameters parameters)
    {
    }
}
