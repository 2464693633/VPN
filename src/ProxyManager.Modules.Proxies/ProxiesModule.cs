using Prism.Ioc;
using Prism.Modularity;
using ProxyManager.Modules.Proxies.Views;

namespace ProxyManager.Modules.Proxies;

public sealed class ProxiesModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterForNavigation<ProxiesView>("ProxiesView");
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
    }
}
