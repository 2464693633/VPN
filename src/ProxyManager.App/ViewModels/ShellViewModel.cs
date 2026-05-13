using Prism.Commands;
using Prism.Mvvm;
using Prism.Navigation.Regions;

namespace ProxyManager.App.ViewModels;

public sealed class ShellViewModel : BindableBase
{
    private readonly IRegionManager _regionManager;

    public DelegateCommand<string> NavigateCommand { get; }

    public ShellViewModel(IRegionManager regionManager)
    {
        _regionManager = regionManager;
        NavigateCommand = new DelegateCommand<string>(Navigate);
    }

    private void Navigate(string viewName)
    {
        _regionManager.RequestNavigate("ContentRegion", viewName);
    }
}
