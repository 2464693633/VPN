using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using Prism.Events;
using ProxyManager.Core.Events;
using ProxyManager.Core.Interop;
using ProxyManager.Core.Models;

namespace ProxyManager.Core.Services;

public sealed class SingBoxService : ISingBoxService, IDisposable
{
    private const string ConfigFileName = "config.json";
    private const string LastGoodConfigFileName = "config.last-good.json";
    private readonly ISettingsService _settingsService;
    private readonly IEventAggregator _eventAggregator;
    private readonly SingBoxConfigBuilder _configBuilder = new();
    private readonly string _singBoxPath;
    private readonly string _runtimeDirectory;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _process;
    private JobObjectHelper? _job;
    private int _restartAttempts;
    private DateTimeOffset _lastStartAt;
    private bool _isStopping;

    public SingBoxStatus Status { get; private set; } = SingBoxStatus.Stopped;

    public SingBoxService(ISettingsService settingsService, IEventAggregator eventAggregator)
    {
        _settingsService = settingsService;
        _eventAggregator = eventAggregator;
        var baseDirectory = AppContext.BaseDirectory;
        _singBoxPath = Path.GetFullPath(Path.Combine(baseDirectory, "tools", "sing-box", "sing-box.exe"));
        _runtimeDirectory = Path.GetFullPath(Path.Combine(baseDirectory, "runtime"));
        HardenRuntimeDirectory();
    }

    public async Task ApplyConfigAsync(AppSettings settings, CancellationToken ct = default)
    {
        EnsureStartableSettings(settings);
        var tunName = SingBoxConfigBuilder.CreateTunInterfaceName(settings.TunInterfacePrefix);
        var configPath = await _configBuilder.WriteConfigAsync(settings, _runtimeDirectory, tunName, ct);
        try
        {
            await ValidateConfigAsync(configPath, ct);
            await BackupLastGoodConfigAsync(configPath, ct);
        }
        catch
        {
            await RestoreLastGoodConfigAsync(ct);
            throw;
        }
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        return StartAsync(ct, resetCrashCounter: true, useLifecycleLock: true);
    }

    private async Task StartAsync(CancellationToken ct, bool resetCrashCounter, bool useLifecycleLock)
    {
        if (useLifecycleLock)
        {
            await _lifecycleLock.WaitAsync(ct);
        }

        try
        {
            await StartCoreAsync(ct, resetCrashCounter);
        }
        finally
        {
            if (useLifecycleLock)
            {
                _lifecycleLock.Release();
            }
        }
    }

    private async Task StartCoreAsync(CancellationToken ct, bool resetCrashCounter)
    {
        if (Status is SingBoxStatus.Running or SingBoxStatus.Starting)
        {
            return;
        }

        if (resetCrashCounter)
        {
            _restartAttempts = 0;
        }

        if (!File.Exists(_singBoxPath))
        {
            PublishLog($"未找到 sing-box：{_singBoxPath}");
            SetStatus(SingBoxStatus.Error);
            throw new FileNotFoundException("sing-box executable was not found.", _singBoxPath);
        }

        SetStatus(SingBoxStatus.Starting);
        EnsureStartableSettings(_settingsService.Current);
        var tunName = SingBoxConfigBuilder.CreateTunInterfaceName(_settingsService.Current.TunInterfacePrefix);
        var configPath = await _configBuilder.WriteConfigAsync(_settingsService.Current, _runtimeDirectory, tunName, ct);
        try
        {
            await ValidateConfigAsync(configPath, ct);
        }
        catch
        {
            await RestoreLastGoodConfigAsync(ct);
            SetStatus(SingBoxStatus.Error);
            throw;
        }

        await StartProcessAsync(configPath, backupAfterStart: true, ct);
    }

    private async Task StartProcessAsync(string configPath, bool backupAfterStart, CancellationToken ct)
    {
        _job = new JobObjectHelper();
        try
        {
            _process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _singBoxPath,
                    Arguments = $"run -c \"{configPath}\"",
                    WorkingDirectory = Path.GetDirectoryName(_singBoxPath)!,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                },
                EnableRaisingEvents = true
            };

            _process.OutputDataReceived += (_, e) => PublishLog(e.Data);
            _process.ErrorDataReceived += (_, e) => PublishLog(e.Data);
            _process.Exited += OnProcessExited;
            _process.Start();
            _lastStartAt = DateTimeOffset.UtcNow;
            _job.Assign(_process);
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();

            if (backupAfterStart)
            {
                await BackupLastGoodConfigAsync(configPath, ct);
            }

            SetStatus(SingBoxStatus.Running);
        }
        catch
        {
            _process?.Dispose();
            _process = null;
            _job?.Dispose();
            _job = null;
            throw;
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct);
        try
        {
            await StopCoreAsync(ct, cleanupSensitiveConfigs: true);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task StopCoreAsync(CancellationToken ct, bool cleanupSensitiveConfigs)
    {
        if (_process is null)
        {
            SetStatus(SingBoxStatus.Stopped);
            if (cleanupSensitiveConfigs)
            {
                CleanupSensitiveConfigFiles();
            }

            return;
        }

        _isStopping = true;
        SetStatus(SingBoxStatus.Stopping);
        _process.Exited -= OnProcessExited;

        try
        {
            if (!_process.HasExited)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
                try
                {
                    _process.Kill(entireProcessTree: true);
                    await _process.WaitForExitAsync(linked.Token);
                }
                catch (InvalidOperationException)
                {
                    // The process may have exited between HasExited and Kill.
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested)
                    {
                        throw;
                    }

                    PublishLog("停止 sing-box 超时，进程可能仍在退出中。");
                }
            }
        }
        finally
        {
            _process.Dispose();
            _process = null;
            _job?.Dispose();
            _job = null;
            _restartAttempts = 0;
            _isStopping = false;
            if (cleanupSensitiveConfigs)
            {
                CleanupSensitiveConfigFiles();
            }

            SetStatus(SingBoxStatus.Stopped);
        }
    }

    public async Task RestartAsync(CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct);
        try
        {
            if (Status is not SingBoxStatus.Running)
            {
                await StartCoreAsync(ct, resetCrashCounter: true);
                return;
            }

            EnsureStartableSettings(_settingsService.Current);
            var tunName = SingBoxConfigBuilder.CreateTunInterfaceName(_settingsService.Current.TunInterfacePrefix);
            var configPath = await _configBuilder.WriteConfigAsync(_settingsService.Current, _runtimeDirectory, tunName, ct);
            try
            {
                await ValidateConfigAsync(configPath, ct);
            }
            catch
            {
                await RestoreLastGoodConfigAsync(ct);
                SetStatus(SingBoxStatus.Running);
                PublishLog("新配置校验失败，已保留当前运行中的 sing-box 进程。");
                throw;
            }

            await StopCoreAsync(ct, cleanupSensitiveConfigs: false);
            SetStatus(SingBoxStatus.Starting);
            try
            {
                await StartProcessAsync(configPath, backupAfterStart: true, ct);
            }
            catch (Exception ex)
            {
                PublishLog($"使用新配置启动 sing-box 失败：{ex.Message}");
                await RestoreLastGoodConfigAsync(ct);
                if (await TryStartLastGoodConfigAsync(ct))
                {
                    PublishLog("已使用上一次可用配置恢复 sing-box。");
                    return;
                }

                SetStatus(SingBoxStatus.Error);
                throw;
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public void Dispose()
    {
        _process?.Dispose();
        _job?.Dispose();
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        _ = HandleProcessExitAsync(sender as Process);
    }

    private async Task HandleProcessExitAsync(Process? exitedProcess)
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            if (exitedProcess is not null && !ReferenceEquals(exitedProcess, _process))
            {
                return;
            }

            if (_isStopping)
            {
                return;
            }

            PublishLog("sing-box 异常退出。");
            _process?.Dispose();
            _process = null;
            _job?.Dispose();
            _job = null;

            if (DateTimeOffset.UtcNow - _lastStartAt >= TimeSpan.FromSeconds(30))
            {
                _restartAttempts = 0;
            }

            if (_restartAttempts++ < 3)
            {
                await StartCoreAsync(CancellationToken.None, resetCrashCounter: false);
                return;
            }

            SetStatus(SingBoxStatus.Error);
        }
        catch (Exception ex)
        {
            PublishLog($"sing-box 重启失败：{ex.Message}");
            SetStatus(SingBoxStatus.Error);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private void SetStatus(SingBoxStatus status)
    {
        Status = status;
        _eventAggregator.GetEvent<SingBoxStatusChangedEvent>().Publish(status);
    }

    private static void EnsureStartableSettings(AppSettings settings)
    {
        if (!settings.ProxyServers.Any(p => p.IsEnabled))
        {
            throw new InvalidOperationException("请先添加并启用至少一个代理服务器。");
        }
    }

    private async Task ValidateConfigAsync(string configPath, CancellationToken ct)
    {
        if (!File.Exists(_singBoxPath))
        {
            PublishLog($"未找到 sing-box，已跳过配置校验：{_singBoxPath}");
            return;
        }

        var result = await CheckConfigAsync(configPath, ct);
        if (!result.IsSuccess)
        {
            PublishLog($"sing-box 配置校验失败，退出码：{result.ExitCode}。");
            PublishCheckOutput(result);
            throw new InvalidOperationException("sing-box 配置校验失败，已拒绝启动。");
        }

        PublishLog("sing-box 配置校验通过。");
    }

    private async Task<bool> TryStartLastGoodConfigAsync(CancellationToken ct)
    {
        var backupPath = Path.Combine(_runtimeDirectory, LastGoodConfigFileName);
        if (!File.Exists(backupPath))
        {
            PublishLog("无法恢复 sing-box：上一次可用配置不存在。");
            return false;
        }

        try
        {
            await StartProcessAsync(backupPath, backupAfterStart: false, ct);
            return true;
        }
        catch (Exception ex)
        {
            PublishLog($"使用上一次可用配置启动 sing-box 失败：{ex.Message}");
            return false;
        }
    }

    private async Task<SingBoxCheckResult> CheckConfigAsync(string configPath, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = _singBoxPath,
                Arguments = $"check -c \"{configPath}\"",
                WorkingDirectory = Path.GetDirectoryName(_singBoxPath)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        process.Start();
        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        return new SingBoxCheckResult(
            process.ExitCode,
            await stdoutTask,
            await stderrTask);
    }

    private async Task BackupLastGoodConfigAsync(string configPath, CancellationToken ct)
    {
        var backupPath = Path.Combine(_runtimeDirectory, LastGoodConfigFileName);
        await using var source = File.OpenRead(configPath);
        await using var destination = File.Create(backupPath);
        await source.CopyToAsync(destination, ct);
    }

    private async Task RestoreLastGoodConfigAsync(CancellationToken ct)
    {
        var backupPath = Path.Combine(_runtimeDirectory, LastGoodConfigFileName);
        var configPath = Path.Combine(_runtimeDirectory, ConfigFileName);
        if (!File.Exists(backupPath))
        {
            PublishLog("没有可用于恢复的上一次可用 sing-box 配置。");
            return;
        }

        await using var source = File.OpenRead(backupPath);
        await using var destination = File.Create(configPath);
        await source.CopyToAsync(destination, ct);
        PublishLog("配置校验失败，已恢复上一次可用 sing-box 配置。");
    }

    private void PublishCheckOutput(SingBoxCheckResult result)
    {
        foreach (var line in SplitLines(result.StandardOutput))
        {
            PublishLog($"配置校验输出：{line}");
        }

        foreach (var line in SplitLines(result.StandardError))
        {
            PublishLog($"配置校验错误：{line}");
        }
    }

    private static IEnumerable<string> SplitLines(string value)
    {
        return value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private void PublishLog(string? message)
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            _eventAggregator.GetEvent<SingBoxLogEvent>().Publish(message);
        }
    }

    private void HardenRuntimeDirectory()
    {
        try
        {
            Directory.CreateDirectory(_runtimeDirectory);
            var directoryInfo = new DirectoryInfo(_runtimeDirectory);
            var security = new DirectorySecurity();
            var currentUser = WindowsIdentity.GetCurrent().User;
            if (currentUser is not null)
            {
                security.AddAccessRule(new FileSystemAccessRule(
                    currentUser,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));
            }

            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            directoryInfo.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            PublishLog($"runtime 目录权限加固失败：{ex.Message}");
        }
    }

    private void CleanupSensitiveConfigFiles()
    {
        DeleteIfExists(Path.Combine(_runtimeDirectory, ConfigFileName));
        DeleteIfExists(Path.Combine(_runtimeDirectory, LastGoodConfigFileName));
    }

    private void DeleteIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            PublishLog($"清理敏感配置失败：{ex.Message}");
        }
    }

    private sealed record SingBoxCheckResult(int ExitCode, string StandardOutput, string StandardError)
    {
        public bool IsSuccess => ExitCode == 0;
    }
}
