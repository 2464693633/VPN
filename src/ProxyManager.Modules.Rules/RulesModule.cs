using Prism.Ioc;
using Prism.Modularity;
using ProxyManager.Modules.Rules.Services;
using ProxyManager.Modules.Rules.Views;

namespace ProxyManager.Modules.Rules;

public sealed class RulesModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterForNavigation<RulesView>("RulesView");
        containerRegistry.RegisterSingleton<IFolderPickerService, FolderPickerService>();
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
    }
}
