using System.Windows;
using ProxyManager.Core.Models;
using ProxyManager.Core.Services;
using WinForms = System.Windows.Forms;

namespace ProxyManager.App.Views;

public partial class Shell : Window, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly ISingBoxService _singBoxService;
    private readonly WinForms.NotifyIcon _notifyIcon;
    private WinForms.ToolStripMenuItem? _ruleModeMenuItem;
    private WinForms.ToolStripMenuItem? _globalModeMenuItem;
    private bool _isExitRequested;
    private bool _isStoppingForExit;

    public Shell(ISettingsService settingsService, ISingBoxService singBoxService)
    {
        _settingsService = settingsService;
        _singBoxService = singBoxService;
        InitializeComponent();
        _notifyIcon = CreateNotifyIcon();
        StateChanged += OnStateChanged;
        Closing += OnClosing;
        Closed += OnClosed;
    }

    private WinForms.NotifyIcon CreateNotifyIcon()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("打开主窗口", null, (_, _) => ShowMainWindow());
        menu.Items.Add("启动代理", null, async (_, _) => await RunTrayActionAsync(_singBoxService.StartAsync));
        menu.Items.Add("停止代理", null, async (_, _) => await RunTrayActionAsync(_singBoxService.StopAsync));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        _ruleModeMenuItem = new WinForms.ToolStripMenuItem("规则模式", null, async (_, _) => await ChangeModeFromTrayAsync(ProxyMode.Rule));
        _globalModeMenuItem = new WinForms.ToolStripMenuItem("全局模式", null, async (_, _) => await ChangeModeFromTrayAsync(ProxyMode.Global));
        menu.Items.Add(_ruleModeMenuItem);
        menu.Items.Add(_globalModeMenuItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("退出", null, async (_, _) => await ExitFromTrayAsync());
        menu.Opening += (_, _) => RefreshTrayMenu();

        var notifyIcon = new WinForms.NotifyIcon
        {
            Text = "ProxyManager",
            Icon = LoadTrayIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
        notifyIcon.DoubleClick += (_, _) => ShowMainWindow();
        return notifyIcon;
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        var iconUri = new Uri("pack://application:,,,/ProxyManager.App;component/Assets/ProxyManager.ico", UriKind.Absolute);
        using var stream = System.Windows.Application.GetResourceStream(iconUri)?.Stream;
        if (stream is not null)
        {
            using var icon = new System.Drawing.Icon(stream);
            return (System.Drawing.Icon)icon.Clone();
        }

        return System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "") ?? System.Drawing.SystemIcons.Application;
    }

    private void RefreshTrayMenu()
    {
        if (_ruleModeMenuItem is not null)
        {
            _ruleModeMenuItem.Checked = _settingsService.Current.Mode == ProxyMode.Rule;
        }

        if (_globalModeMenuItem is not null)
        {
            _globalModeMenuItem.Checked = _settingsService.Current.Mode == ProxyMode.Global;
        }
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && _settingsService.Current.MinimizeToTray)
        {
            Hide();
            _notifyIcon.BalloonTipTitle = "ProxyManager";
            _notifyIcon.BalloonTipText = "程序已最小化到托盘。";
            _notifyIcon.ShowBalloonTip(1500);
        }
    }

    private void ShowMainWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private async Task RunTrayActionAsync(Func<CancellationToken, Task> action)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await action(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            WinForms.MessageBox.Show(
                "操作超时，请稍后查看代理核心状态。",
                "ProxyManager",
                WinForms.MessageBoxButtons.OK,
                WinForms.MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            WinForms.MessageBox.Show(
                ex.Message,
                "ProxyManager",
                WinForms.MessageBoxButtons.OK,
                WinForms.MessageBoxIcon.Error);
        }
    }

    private async Task ChangeModeFromTrayAsync(ProxyMode mode)
    {
        if (_settingsService.Current.Mode == mode)
        {
            return;
        }

        await RunTrayActionAsync(async ct =>
        {
            _settingsService.Current.Mode = mode;
            await _settingsService.SaveAsync(ct);
            if (_singBoxService.Status == SingBoxStatus.Running)
            {
                await _singBoxService.RestartAsync(ct);
            }
            else if (_settingsService.Current.ProxyServers.Any(p => p.IsEnabled))
            {
                await _singBoxService.ApplyConfigAsync(_settingsService.Current, ct);
            }
        });

        RefreshTrayMenu();
    }

    private async Task ExitFromTrayAsync()
    {
        if (!ConfirmExit())
        {
            return;
        }

        _isExitRequested = true;
        await StopAndShutdownAsync();
    }

    private static bool ConfirmExit()
    {
        return WinForms.MessageBox.Show(
            "退出 ProxyManager 将停止代理核心。确定要退出吗？",
            "ProxyManager",
            WinForms.MessageBoxButtons.YesNo,
            WinForms.MessageBoxIcon.Question,
            WinForms.MessageBoxDefaultButton.Button2) == WinForms.DialogResult.Yes;
    }

    private async void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_isExitRequested && _settingsService.Current.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        if (_isExitRequested)
        {
            return;
        }

        if (_isStoppingForExit)
        {
            return;
        }

        if (!ConfirmExit())
        {
            e.Cancel = true;
            return;
        }

        e.Cancel = true;
        await StopAndShutdownAsync();
    }

    private async Task StopAndShutdownAsync()
    {
        if (_isStoppingForExit)
        {
            return;
        }

        _isStoppingForExit = true;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await _singBoxService.StopAsync(timeout.Token);
        }
        finally
        {
            _isStoppingForExit = false;
            _isExitRequested = true;
            System.Windows.Application.Current.Shutdown();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        Dispose();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
