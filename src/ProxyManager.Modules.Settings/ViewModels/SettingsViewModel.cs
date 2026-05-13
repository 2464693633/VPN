using System.Diagnostics;
using Prism.Commands;
using Prism.Mvvm;
using ProxyManager.Core.Models;
using ProxyManager.Core.Services;

namespace ProxyManager.Modules.Settings.ViewModels;

public sealed class SettingsViewModel : BindableBase
{
    private readonly ISettingsService _settingsService;
    private readonly IAutoStartService _autoStartService;
    private readonly ISingBoxService _singBoxService;
    private bool _startWithWindows;
    private bool _minimizeToTray;
    private string _apiAddress;
    private string _logLevel;
    private string _tunInterfacePrefix;
    private string _saveMessage = "";
    private ProxyModeOption? _selectedModeOption;

    public IReadOnlyList<ProxyModeOption> ModeOptions { get; } =
    [
        new("规则模式：只让代理应用列表中的程序走代理", ProxyMode.Rule),
        new("全局模式：所有软件都走代理", ProxyMode.Global)
    ];

    public ProxyModeOption? SelectedModeOption
    {
        get => _selectedModeOption;
        set => SetProperty(ref _selectedModeOption, value);
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set => SetProperty(ref _startWithWindows, value);
    }

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set => SetProperty(ref _minimizeToTray, value);
    }

    public string ApiAddress
    {
        get => _apiAddress;
        set => SetProperty(ref _apiAddress, value);
    }

    public string LogLevel
    {
        get => _logLevel;
        set => SetProperty(ref _logLevel, value);
    }

    public string TunInterfacePrefix
    {
        get => _tunInterfacePrefix;
        set => SetProperty(ref _tunInterfacePrefix, value);
    }

    public string SaveMessage
    {
        get => _saveMessage;
        set => SetProperty(ref _saveMessage, value);
    }

    public string SettingsPath => _settingsService.SettingsPath;
    public string ClashApiSecret => _settingsService.Current.ClashApiSecret;
    public DelegateCommand SaveCommand { get; }

    public SettingsViewModel(ISettingsService settingsService, IAutoStartService autoStartService, ISingBoxService singBoxService)
    {
        _settingsService = settingsService;
        _autoStartService = autoStartService;
        _singBoxService = singBoxService;
        _startWithWindows = settingsService.Current.StartWithWindows;
        _minimizeToTray = settingsService.Current.MinimizeToTray;
        _apiAddress = settingsService.Current.SingBoxApiAddress;
        _logLevel = settingsService.Current.LogLevel;
        _tunInterfacePrefix = settingsService.Current.TunInterfacePrefix;
        _selectedModeOption = ModeOptions.First(option => option.Value == settingsService.Current.Mode);
        SaveCommand = new DelegateCommand(async () => await SaveAsync());
    }

    private async Task SaveAsync()
    {
        try
        {
            _settingsService.Current.Mode = SelectedModeOption?.Value ?? ProxyMode.Rule;
            _settingsService.Current.StartWithWindows = StartWithWindows;
            _settingsService.Current.MinimizeToTray = MinimizeToTray;
            _settingsService.Current.SingBoxApiAddress = ApiAddress.StartsWith("127.0.0.1:", StringComparison.Ordinal) ? ApiAddress : "127.0.0.1:9090";
            _settingsService.Current.LogLevel = LogLevel;
            _settingsService.Current.TunInterfacePrefix = TunInterfacePrefix;
            await _settingsService.SaveAsync();
            var exePath = Process.GetCurrentProcess().MainModule?.FileName ?? Environment.ProcessPath ?? "";
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                await _autoStartService.SetEnabledAsync(StartWithWindows, exePath);
            }

            var applyMessage = await ApplySavedSettingsAsync();
            SaveMessage = $"设置已保存。{applyMessage}";
        }
        catch (Exception ex)
        {
            SaveMessage = $"保存失败：{ex.Message}";
        }
    }

    private async Task<string> ApplySavedSettingsAsync()
    {
        if (!_settingsService.Current.ProxyServers.Any(p => p.IsEnabled))
        {
            return "尚未配置代理服务器，启动前请先添加并启用一个代理。";
        }

        if (_singBoxService.Status == SingBoxStatus.Running)
        {
            await _singBoxService.RestartAsync();
            return "代理核心已重启并应用新设置。";
        }

        await _singBoxService.ApplyConfigAsync(_settingsService.Current);
        return "新设置将在下次启动代理核心时生效。";
    }
}

public sealed record ProxyModeOption(string Name, ProxyMode Value);
