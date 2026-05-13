using System.Windows;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Modularity;
using ProxyManager.App.Views;
using ProxyManager.Core.Services;
using ProxyManager.Modules.Dashboard;
using ProxyManager.Modules.Proxies;
using ProxyManager.Modules.Proxies.Dialogs;
using ProxyManager.Modules.Proxies.ViewModels;
using ProxyManager.Modules.Rules;
using ProxyManager.Modules.Rules.Dialogs;
using ProxyManager.Modules.Rules.ViewModels;
using ProxyManager.Modules.Settings;
using ProxyManager.SingBoxClient;
using Wpf.Ui.Appearance;

namespace ProxyManager.App;

public partial class App : PrismApplication
{
    protected override Window CreateShell()
    {
        ApplicationThemeManager.Apply(ApplicationTheme.Light);
        return Container.Resolve<Shell>();
    }

    protected override void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterSingleton<ISettingsService, SettingsService>();
        containerRegistry.RegisterSingleton<ISingBoxService, SingBoxService>();
        containerRegistry.RegisterSingleton<ISingBoxApiClient, SingBoxApiClient>();
        containerRegistry.RegisterSingleton<IProcessMonitorService, ProcessMonitorService>();
        containerRegistry.RegisterSingleton<IAutoStartService, AutoStartService>();
        containerRegistry.RegisterSingleton<IProxyTestService, ProxyTestService>();

        containerRegistry.RegisterDialog<AddProxyDialog, AddProxyDialogViewModel>();
        containerRegistry.RegisterDialog<SelectProcessDialog, SelectProcessDialogViewModel>();
    }

    protected override IModuleCatalog CreateModuleCatalog()
    {
        var catalog = new ModuleCatalog();
        catalog.AddModule<DashboardModule>();
        catalog.AddModule<ProxiesModule>();
        catalog.AddModule<RulesModule>();
        catalog.AddModule<SettingsModule>();
        return catalog;
    }

    protected override async void OnInitialized()
    {
        try
        {
            await Container.Resolve<ISettingsService>().LoadAsync();
            base.OnInitialized();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"加载配置失败，应用无法启动。\n\n{ex.Message}",
                "ProxyManager",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }
}
