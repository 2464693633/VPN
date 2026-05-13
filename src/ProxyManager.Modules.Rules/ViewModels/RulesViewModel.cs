using System.Collections.ObjectModel;
using System.IO;
using Prism.Commands;
using Prism.Mvvm;
using ProxyManager.Core.Models;
using ProxyManager.Core.Services;
using ProxyManager.Modules.Rules.Services;

namespace ProxyManager.Modules.Rules.ViewModels;

public sealed class RulesViewModel : BindableBase
{
    private readonly ISettingsService _settingsService;
    private readonly ISingBoxService _singBoxService;
    private readonly IProcessMonitorService _processMonitorService;
    private readonly IFolderPickerService _folderPickerService;
    private ProcessRule? _selectedRule;
    private string? _selectedProcess;
    private string _directoryPath = "";
    private string _saveMessage = "";
    private bool _directoryCleanMode;

    public ObservableCollection<ProcessRule> Rules { get; } = [];
    public ObservableCollection<string> RunningProcesses { get; } = [];
    public ProcessRule? SelectedRule
    {
        get => _selectedRule;
        set => SetProperty(ref _selectedRule, value);
    }

    public string? SelectedProcess
    {
        get => _selectedProcess;
        set => SetProperty(ref _selectedProcess, value);
    }

    public string DirectoryPath
    {
        get => _directoryPath;
        set => SetProperty(ref _directoryPath, value);
    }

    public string SaveMessage
    {
        get => _saveMessage;
        set => SetProperty(ref _saveMessage, value);
    }

    public bool DirectoryCleanMode
    {
        get => _directoryCleanMode;
        set => SetProperty(ref _directoryCleanMode, value);
    }

    public DelegateCommand AddRuleCommand { get; }
    public DelegateCommand AddDirectoryRuleCommand { get; }
    public DelegateCommand DeleteRuleCommand { get; }
    public DelegateCommand MoveUpCommand { get; }
    public DelegateCommand MoveDownCommand { get; }
    public DelegateCommand RefreshProcessesCommand { get; }
    public DelegateCommand SaveCommand { get; }

    public RulesViewModel(ISettingsService settingsService, ISingBoxService singBoxService, IProcessMonitorService processMonitorService, IFolderPickerService folderPickerService)
    {
        _settingsService = settingsService;
        _singBoxService = singBoxService;
        _processMonitorService = processMonitorService;
        _folderPickerService = folderPickerService;
        foreach (var rule in _settingsService.Current.ProcessRules.OrderBy(r => r.Priority))
        {
            Rules.Add(rule);
        }

        AddRuleCommand = new DelegateCommand(AddRule, () => !string.IsNullOrWhiteSpace(SelectedProcess))
            .ObservesProperty(() => SelectedProcess);
        AddDirectoryRuleCommand = new DelegateCommand(AddDirectoryRule);
        DeleteRuleCommand = new DelegateCommand(DeleteRule, () => SelectedRule is not null).ObservesProperty(() => SelectedRule);
        MoveUpCommand = new DelegateCommand(() => Move(-1), () => SelectedRule is not null).ObservesProperty(() => SelectedRule);
        MoveDownCommand = new DelegateCommand(() => Move(1), () => SelectedRule is not null).ObservesProperty(() => SelectedRule);
        RefreshProcessesCommand = new DelegateCommand(RefreshProcesses);
        SaveCommand = new DelegateCommand(async () => await SaveAsync());
        RefreshProcesses();
    }

    private void AddRule()
    {
        if (string.IsNullOrWhiteSpace(SelectedProcess))
        {
            return;
        }

        Rules.Add(new ProcessRule
        {
            ProcessName = SelectedProcess.Trim().ToLowerInvariant(),
            TargetType = ProcessRuleTargetType.ProcessName,
            Action = RuleAction.Proxy,
            Priority = Rules.Count + 1
        });
        Reindex();
    }

    private void AddDirectoryRule()
    {
        var selectedDirectory = _folderPickerService.PickFolder();
        if (!string.IsNullOrWhiteSpace(selectedDirectory))
        {
            DirectoryPath = selectedDirectory;
        }

        if (string.IsNullOrWhiteSpace(DirectoryPath))
        {
            return;
        }

        var normalized = DirectoryPath.Trim().TrimEnd('\\', '/');
        var isCleanMode = DirectoryCleanMode;
        Rules.Add(new ProcessRule
        {
            ProcessName = Path.GetFileName(normalized),
            DirectoryPath = normalized,
            TargetType = ProcessRuleTargetType.Directory,
            Action = RuleAction.Proxy,
            IsCleanMode = isCleanMode,
            Priority = Rules.Count + 1
        });
        DirectoryPath = "";
        DirectoryCleanMode = false;
        Reindex();
    }

    private void DeleteRule()
    {
        if (SelectedRule is not null)
        {
            Rules.Remove(SelectedRule);
            Reindex();
        }
    }

    private void Move(int delta)
    {
        if (SelectedRule is null)
        {
            return;
        }

        var oldIndex = Rules.IndexOf(SelectedRule);
        var newIndex = oldIndex + delta;
        if (newIndex < 0 || newIndex >= Rules.Count)
        {
            return;
        }

        Rules.Move(oldIndex, newIndex);
        Reindex();
    }

    private void RefreshProcesses()
    {
        RunningProcesses.Clear();
        foreach (var processName in _processMonitorService.GetRunningProcessNames())
        {
            RunningProcesses.Add(processName);
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            Reindex();
            _settingsService.Current.ProcessRules = Rules.ToList();
            await _settingsService.SaveAsync();
            var applyMessage = await ApplySavedSettingsAsync();
            SaveMessage = $"代理应用规则已保存。{applyMessage}";
        }
        catch (Exception ex)
        {
            SaveMessage = $"保存失败：{ex.Message}";
        }
    }

    private void Reindex()
    {
        for (var i = 0; i < Rules.Count; i++)
        {
            Rules[i].Priority = i + 1;
            if (Rules[i].TargetType == ProcessRuleTargetType.ProcessName)
            {
                Rules[i].ProcessName = Rules[i].ProcessName.ToLowerInvariant();
                Rules[i].IsCleanMode = false;
            }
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
            return "代理核心已重启并应用新规则。";
        }

        await _singBoxService.ApplyConfigAsync(_settingsService.Current);
        return "新规则将在下次启动代理核心时生效。";
    }
}
