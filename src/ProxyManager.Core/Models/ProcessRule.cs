using Prism.Mvvm;

namespace ProxyManager.Core.Models;

public class ProcessRule : BindableBase
{
    private bool _isEnabled = true;
    private ProcessRuleTargetType _targetType = ProcessRuleTargetType.ProcessName;
    private string _processName = "";
    private string? _directoryPath;
    private RuleAction _action;
    private Guid? _proxyServerId;
    private int _priority;
    private bool _isCleanMode;

    public Guid Id { get; set; } = Guid.NewGuid();

    public ProcessRuleTargetType TargetType
    {
        get => _targetType;
        set => SetProperty(ref _targetType, value);
    }

    public string ProcessName
    {
        get => _processName;
        set => SetProperty(ref _processName, value);
    }

    public string? DirectoryPath
    {
        get => _directoryPath;
        set => SetProperty(ref _directoryPath, value);
    }

    public RuleAction Action
    {
        get => _action;
        set => SetProperty(ref _action, value);
    }

    public Guid? ProxyServerId
    {
        get => _proxyServerId;
        set => SetProperty(ref _proxyServerId, value);
    }

    public int Priority
    {
        get => _priority;
        set => SetProperty(ref _priority, value);
    }

    public bool IsCleanMode
    {
        get => _isCleanMode;
        set => SetProperty(ref _isCleanMode, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }
}
