using System.Collections.ObjectModel;
using Prism.Commands;
using Prism.Mvvm;
using ProxyManager.Core.Models;
using ProxyManager.Core.Security;
using ProxyManager.Core.Services;

namespace ProxyManager.Modules.Proxies.ViewModels;

public sealed class ProxiesViewModel : BindableBase
{
    private readonly ISettingsService _settingsService;
    private readonly IProxyTestService _proxyTestService;
    private readonly ISingBoxService _singBoxService;
    private string _name = "";
    private string _host = "";
    private string _port = "";
    private string _username = "";
    private string _password = "";
    private string _testResult = "";
    private bool _isTesting;
    private ProxyProtocol _selectedProtocol = ProxyProtocol.Socks5;
    private ProxyServer? _selectedProxy;

    public ObservableCollection<ProxyServer> Proxies { get; } = [];

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Host
    {
        get => _host;
        set => SetProperty(ref _host, value);
    }

    public string Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public ProxyProtocol SelectedProtocol
    {
        get => _selectedProtocol;
        set => SetProperty(ref _selectedProtocol, value);
    }

    public ProxyServer? SelectedProxy
    {
        get => _selectedProxy;
        set => SetProperty(ref _selectedProxy, value);
    }

    public string TestResult
    {
        get => _testResult;
        set => SetProperty(ref _testResult, value);
    }

    public bool IsTesting
    {
        get => _isTesting;
        set => SetProperty(ref _isTesting, value);
    }

    public DelegateCommand AddSingleCommand { get; }
    public DelegateCommand DeleteCommand { get; }
    public DelegateCommand SetDefaultCommand { get; }
    public DelegateCommand TestCommand { get; }
    public DelegateCommand SaveCommand { get; }

    public ProxiesViewModel(ISettingsService settingsService, IProxyTestService proxyTestService, ISingBoxService singBoxService)
    {
        _settingsService = settingsService;
        _proxyTestService = proxyTestService;
        _singBoxService = singBoxService;
        foreach (var proxy in _settingsService.Current.ProxyServers)
        {
            Proxies.Add(proxy);
        }

        AddSingleCommand = new DelegateCommand(AddSingle);
        DeleteCommand = new DelegateCommand(DeleteSelected, () => SelectedProxy is not null).ObservesProperty(() => SelectedProxy);
        SetDefaultCommand = new DelegateCommand(SetDefault, () => SelectedProxy is not null).ObservesProperty(() => SelectedProxy);
        TestCommand = new DelegateCommand(async () => await TestSelectedAsync(), () => SelectedProxy is not null && !IsTesting)
            .ObservesProperty(() => SelectedProxy)
            .ObservesProperty(() => IsTesting);
        SaveCommand = new DelegateCommand(async () => await SaveAsync());
    }

    private void AddSingle()
    {
        if (!int.TryParse(Port, out var parsedPort) || string.IsNullOrWhiteSpace(Host))
        {
            return;
        }

        Proxies.Add(new ProxyServer
        {
            Name = string.IsNullOrWhiteSpace(Name) ? Host.Trim() : Name.Trim(),
            Host = Host.Trim(),
            Port = parsedPort,
            Protocol = SelectedProtocol,
            Username = string.IsNullOrWhiteSpace(Username) ? null : Username.Trim(),
            EncryptedPassword = string.IsNullOrEmpty(Password) ? null : DpapiHelper.Encrypt(Password)
        });

        Name = "";
        Host = "";
        Port = "";
        Username = "";
        Password = "";
    }

    private void DeleteSelected()
    {
        if (SelectedProxy is not null)
        {
            var deletedId = SelectedProxy.Id;
            Proxies.Remove(SelectedProxy);
            if (_settingsService.Current.DefaultProxyServerId == deletedId)
            {
                _settingsService.Current.DefaultProxyServerId = Proxies.FirstOrDefault(p => p.IsEnabled)?.Id;
                TestResult = _settingsService.Current.DefaultProxyServerId is null
                    ? "已删除默认代理；当前没有可用默认代理。"
                    : "已删除默认代理，并自动选择下一个启用代理。";
            }
        }
    }

    private void SetDefault()
    {
        if (SelectedProxy is not null)
        {
            _settingsService.Current.DefaultProxyServerId = SelectedProxy.Id;
        }
    }

    private async Task TestSelectedAsync()
    {
        if (SelectedProxy is null)
        {
            return;
        }

        IsTesting = true;
        TestResult = "正在测试代理连通性...";
        try
        {
            var result = await _proxyTestService.TestAsync(SelectedProxy);
            TestResult = result.Message;
        }
        finally
        {
            IsTesting = false;
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            _settingsService.Current.ProxyServers = Proxies.ToList();
            NormalizeDefaultProxy();
            await _settingsService.SaveAsync();
            var applyMessage = await ApplySavedSettingsAsync();
            TestResult = $"代理列表已保存。{applyMessage}";
        }
        catch (Exception ex)
        {
            TestResult = $"保存失败：{ex.Message}";
        }
    }

    private void NormalizeDefaultProxy()
    {
        var enabledProxies = _settingsService.Current.ProxyServers.Where(p => p.IsEnabled).ToList();
        if (_settingsService.Current.DefaultProxyServerId is Guid defaultId
            && enabledProxies.Any(p => p.Id == defaultId))
        {
            return;
        }

        _settingsService.Current.DefaultProxyServerId = enabledProxies.FirstOrDefault()?.Id;
    }

    private async Task<string> ApplySavedSettingsAsync()
    {
        if (_singBoxService.Status == SingBoxStatus.Running)
        {
            await _singBoxService.RestartAsync();
            return "代理核心已重启并应用新配置。";
        }

        await _singBoxService.ApplyConfigAsync(_settingsService.Current);
        return "新配置将在下次启动代理核心时生效。";
    }
}
