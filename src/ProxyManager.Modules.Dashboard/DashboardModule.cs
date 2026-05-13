using Prism.Ioc;
using Prism.Modularity;
using Prism.Navigation.Regions;
using ProxyManager.Modules.Dashboard.Views;

namespace ProxyManager.Modules.Dashboard;

public sealed class DashboardModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterForNavigation<DashboardView>("DashboardView");
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
        containerProvider.Resolve<IRegionManager>().RequestNavigate("ContentRegion", "DashboardView");
    }
}
