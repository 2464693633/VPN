namespace ProxyManager.Core.Services;

public interface IProcessMonitorService
{
    IReadOnlyList<string> GetRunningProcessNames();
}
