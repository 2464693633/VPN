using Prism.Ioc;
using Prism.Modularity;
using ProxyManager.Modules.Settings.Views;

namespace ProxyManager.Modules.Settings;

public sealed class SettingsModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterForNavigation<SettingsView>("SettingsView");
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
    }
}
