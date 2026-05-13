using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using ProxyManager.Core.Events;
using ProxyManager.Core.Models;
using ProxyManager.Core.Services;

namespace ProxyManager.Modules.Dashboard.ViewModels;

public sealed class DashboardViewModel : BindableBase, IDisposable
{
    private readonly ISingBoxService _singBoxService;
    private readonly ISingBoxApiClient _singBoxApiClient;
    private readonly ISettingsService _settingsService;
    private readonly IEventAggregator _eventAggregator;
    private CancellationTokenSource? _monitorCts;
    private readonly SubscriptionToken _statusSubscription;
    private readonly SubscriptionToken _trafficSubscription;
    private readonly SubscriptionToken _logSubscription;
    private SingBoxStatus _status = SingBoxStatus.Stopped;
    private long _up;
    private long _down;
    private int _activeConnectionCount;
    private string _connectionStatusMessage = "代理核心未启动。";
    private string _setupStatusMessage = "";
    private string _setupHint = "";
    private bool _canStartProxy;

    public SingBoxStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                RaisePropertyChanged(nameof(StatusText));
            }
        }
    }

    public string StatusText => Status switch
    {
        SingBoxStatus.Stopped => "已停止",
        SingBoxStatus.Starting => "启动中",
        SingBoxStatus.Running => "运行中",
        SingBoxStatus.Stopping => "停止中",
        SingBoxStatus.Error => "异常",
        _ => "未知"
    };

    public long Up
    {
        get => _up;
        set => SetProperty(ref _up, value);
    }

    public long Down
    {
        get => _down;
        set => SetProperty(ref _down, value);
    }

    public int ActiveConnectionCount
    {
        get => _activeConnectionCount;
        set => SetProperty(ref _activeConnectionCount, value);
    }

    public string ConnectionStatusMessage
    {
        get => _connectionStatusMessage;
        set => SetProperty(ref _connectionStatusMessage, value);
    }

    public string SetupStatusMessage
    {
        get => _setupStatusMessage;
        set => SetProperty(ref _setupStatusMessage, value);
    }

    public string SetupHint
    {
        get => _setupHint;
        set => SetProperty(ref _setupHint, value);
    }

    public bool CanStartProxy
    {
        get => _canStartProxy;
        set => SetProperty(ref _canStartProxy, value);
    }

    public ObservableCollection<DashboardConnectionRow> ActiveConnections { get; } = [];
    public ObservableCollection<string> Logs { get; } = [];
    public DelegateCommand StartCommand { get; }
    public DelegateCommand StopCommand { get; }
    public DelegateCommand RestartCommand { get; }

    public DashboardViewModel(ISingBoxService singBoxService, ISingBoxApiClient singBoxApiClient, ISettingsService settingsService, IEventAggregator eventAggregator)
    {
        _singBoxService = singBoxService;
        _singBoxApiClient = singBoxApiClient;
        _settingsService = settingsService;
        _eventAggregator = eventAggregator;
        Status = singBoxService.Status;
        StartCommand = new DelegateCommand(async () => await StartAsync(), () => CanStartProxy)
            .ObservesProperty(() => CanStartProxy);
        StopCommand = new DelegateCommand(async () => await StopAsync());
        RestartCommand = new DelegateCommand(async () => await RestartAsync(), () => CanStartProxy)
            .ObservesProperty(() => CanStartProxy);

        _statusSubscription = _eventAggregator.GetEvent<SingBoxStatusChangedEvent>().Subscribe(s => Status = s, ThreadOption.UIThread);
        _trafficSubscription = _eventAggregator.GetEvent<TrafficUpdatedEvent>().Subscribe(OnTraffic, ThreadOption.UIThread);
        _logSubscription = _eventAggregator.GetEvent<SingBoxLogEvent>().Subscribe(OnLog, ThreadOption.UIThread);
        _settingsService.SettingsChanged += OnSettingsChanged;
        UpdateSetupState();
    }

    private async Task StartAsync()
    {
        UpdateSetupState();
        if (!CanStartProxy)
        {
            ConnectionStatusMessage = SetupHint;
            OnLog($"启动已阻止：{SetupHint}");
            return;
        }

        try
        {
            await _singBoxService.StartAsync();
            StartMonitoring();
        }
        catch (Exception ex)
        {
            OnLog($"启动失败：{ex.Message}");
            ConnectionStatusMessage = "启动失败，查看最近日志。";
        }
    }

    private async Task StopAsync()
    {
        try
        {
            await StopMonitoringAsync();
            await _singBoxService.StopAsync();
            ClearConnections("代理核心已停止。");
        }
        catch (Exception ex)
        {
            OnLog($"停止失败：{ex.Message}");
        }
    }

    private async Task RestartAsync()
    {
        UpdateSetupState();
        if (!CanStartProxy)
        {
            ConnectionStatusMessage = SetupHint;
            OnLog($"重启已阻止：{SetupHint}");
            return;
        }

        try
        {
            await StopMonitoringAsync();
            await _singBoxService.RestartAsync();
            StartMonitoring();
        }
        catch (Exception ex)
        {
            OnLog($"重启失败：{ex.Message}");
            ConnectionStatusMessage = "重启失败，查看最近日志。";
        }
    }

    private void StartMonitoring()
    {
        _monitorCts?.Cancel();
        _monitorCts = new CancellationTokenSource();
        var ct = _monitorCts.Token;
        ConnectionStatusMessage = "正在读取应用连接和代理流量...";
        StartTrafficStream(ct);
        StartConnectionsPolling(ct);
    }

    private void StartTrafficStream(CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var traffic in _singBoxApiClient.StreamTrafficAsync(ct))
                {
                    _eventAggregator.GetEvent<TrafficUpdatedEvent>().Publish(traffic);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _eventAggregator.GetEvent<SingBoxLogEvent>().Publish($"traffic stream error: {ex.Message}");
            }
        }, ct);
    }

    private void StartConnectionsPolling(CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        var response = await _singBoxApiClient.GetConnectionsAsync(ct);
                        await UpdateConnectionsOnUiThreadAsync(response, ct);
                        await Task.Delay(TimeSpan.FromSeconds(2), ct);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _eventAggregator.GetEvent<SingBoxLogEvent>().Publish($"connections monitor error: {ex.Message}");
                        await SetConnectionStatusOnUiThreadAsync("连接明细读取失败，查看最近日志。", ct);
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(3), ct);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _eventAggregator.GetEvent<SingBoxLogEvent>().Publish($"connections monitor crashed: {ex.Message}");
            }
        }, ct);
    }

    private async Task StopMonitoringAsync()
    {
        if (_monitorCts is null)
        {
            return;
        }

        await _monitorCts.CancelAsync();
        _monitorCts.Dispose();
        _monitorCts = null;
    }

    private void OnTraffic(TrafficInfo info)
    {
        Up = info.Up;
        Down = info.Down;
    }

    private void OnLog(string log)
    {
        Logs.Insert(0, log);
        while (Logs.Count > 200)
        {
            Logs.RemoveAt(Logs.Count - 1);
        }
    }

    private async Task UpdateConnectionsOnUiThreadAsync(ConnectionsResponse response, CancellationToken ct)
    {
        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            ActiveConnections.Clear();
            foreach (var connection in response.Connections
                         .OrderByDescending(c => c.Download + c.Upload)
                         .Take(100))
            {
                ActiveConnections.Add(DashboardConnectionRow.FromConnection(connection));
            }

            ActiveConnectionCount = response.Connections.Count;
            ConnectionStatusMessage = response.Connections.Count == 0
                ? "当前没有活跃的应用连接。"
                : $"当前 {response.Connections.Count} 条活跃连接，按已产生流量排序。";
        }, System.Windows.Threading.DispatcherPriority.Background, ct);
    }

    private async Task SetConnectionStatusOnUiThreadAsync(string message, CancellationToken ct)
    {
        await Application.Current.Dispatcher.InvokeAsync(() => ConnectionStatusMessage = message,
            System.Windows.Threading.DispatcherPriority.Background,
            ct);
    }

    private void ClearConnections(string message)
    {
        ActiveConnections.Clear();
        ActiveConnectionCount = 0;
        ConnectionStatusMessage = message;
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            UpdateSetupState();
            return;
        }

        _ = dispatcher.InvokeAsync(UpdateSetupState);
    }

    private void UpdateSetupState()
    {
        var enabledProxyCount = _settingsService.Current.ProxyServers.Count(p => p.IsEnabled);
        var enabledRuleCount = _settingsService.Current.ProcessRules.Count(r => r.IsEnabled);
        CanStartProxy = enabledProxyCount > 0;

        if (enabledProxyCount == 0)
        {
            SetupStatusMessage = "尚未完成首次配置";
            SetupHint = "请先到“代理服务器”添加并启用至少一个代理，再启动代理核心。";
            return;
        }

        if (_settingsService.Current.Mode == ProxyMode.Rule && enabledRuleCount == 0)
        {
            SetupStatusMessage = "代理服务器已配置，规则列表为空";
            SetupHint = "当前是规则模式；请到“代理应用”添加进程或目录规则，否则大多数应用会直连。";
            return;
        }

        SetupStatusMessage = "配置已满足启动条件";
        SetupHint = _settingsService.Current.Mode == ProxyMode.Global
            ? "当前是全局模式，除系统排除项外的连接会走默认代理。"
            : $"当前规则模式有 {enabledRuleCount} 条启用规则。";
    }

    public void Dispose()
    {
        _monitorCts?.Cancel();
        _monitorCts?.Dispose();
        _monitorCts = null;
        _eventAggregator.GetEvent<SingBoxStatusChangedEvent>().Unsubscribe(_statusSubscription);
        _eventAggregator.GetEvent<TrafficUpdatedEvent>().Unsubscribe(_trafficSubscription);
        _eventAggregator.GetEvent<SingBoxLogEvent>().Unsubscribe(_logSubscription);
        _settingsService.SettingsChanged -= OnSettingsChanged;
    }
}

public sealed class DashboardConnectionRow
{
    public string ProcessName { get; init; } = "";
    public string Destination { get; init; } = "";
    public string Route { get; init; } = "";
    public string Status { get; init; } = "";
    public string Upload { get; init; } = "";
    public string Download { get; init; } = "";
    public string StartedAt { get; init; } = "";

    public static DashboardConnectionRow FromConnection(ConnectionInfo connection)
    {
        var outbound = connection.Chains.LastOrDefault()
            ?? RulePayloadOrRule(connection)
            ?? "unknown";

        return new DashboardConnectionRow
        {
            ProcessName = ResolveProcessName(connection),
            Destination = ResolveDestination(connection),
            Route = outbound,
            Status = ResolveStatus(outbound),
            Upload = FormatBytes(connection.Upload),
            Download = FormatBytes(connection.Download),
            StartedAt = connection.Start?.LocalDateTime.ToString("HH:mm:ss") ?? ""
        };
    }

    private static string ResolveProcessName(ConnectionInfo connection)
    {
        if (!string.IsNullOrWhiteSpace(connection.Metadata.Process))
        {
            return connection.Metadata.Process;
        }

        if (!string.IsNullOrWhiteSpace(connection.Metadata.ProcessPath))
        {
            return Path.GetFileName(connection.Metadata.ProcessPath);
        }

        if (!string.IsNullOrWhiteSpace(connection.RulePayload))
        {
            return connection.RulePayload;
        }

        if (!string.IsNullOrWhiteSpace(connection.Rule))
        {
            return connection.Rule;
        }

        if (!string.IsNullOrWhiteSpace(connection.Metadata.Host))
        {
            return connection.Metadata.Host;
        }

        if (!string.IsNullOrWhiteSpace(connection.Destination))
        {
            return connection.Destination;
        }

        if (!string.IsNullOrWhiteSpace(connection.Metadata.DestinationIp))
        {
            return connection.Metadata.DestinationIp;
        }

        return string.IsNullOrWhiteSpace(connection.Type) ? "未识别来源" : connection.Type;
    }

    private static string ResolveDestination(ConnectionInfo connection)
    {
        if (!string.IsNullOrWhiteSpace(connection.Metadata.Host))
        {
            return AppendPort(connection.Metadata.Host, connection.Metadata.DestinationPort);
        }

        if (!string.IsNullOrWhiteSpace(connection.Destination))
        {
            return connection.Destination;
        }

        if (!string.IsNullOrWhiteSpace(connection.Metadata.DestinationIp))
        {
            return AppendPort(connection.Metadata.DestinationIp, connection.Metadata.DestinationPort);
        }

        return "未知目标";
    }

    private static string AppendPort(string host, int port)
    {
        return port > 0 ? $"{host}:{port}" : host;
    }

    private static string ResolveStatus(string outbound)
    {
        if (outbound.Contains("block", StringComparison.OrdinalIgnoreCase))
        {
            return "已阻止";
        }

        if (outbound.Contains("direct", StringComparison.OrdinalIgnoreCase))
        {
            return "直连";
        }

        if (outbound.Contains("proxy", StringComparison.OrdinalIgnoreCase))
        {
            return "代理成功";
        }

        return "已连接";
    }

    private static string? RulePayloadOrRule(ConnectionInfo connection)
    {
        if (!string.IsNullOrWhiteSpace(connection.RulePayload))
        {
            return connection.RulePayload;
        }

        return string.IsNullOrWhiteSpace(connection.Rule) ? null : connection.Rule;
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var value = (double)Math.Max(0, bytes);
        var unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0 ? $"{value:0} {units[unitIndex]}" : $"{value:0.##} {units[unitIndex]}";
    }
}
