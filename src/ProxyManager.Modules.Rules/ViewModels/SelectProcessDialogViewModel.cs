using System.Collections.ObjectModel;
using Prism.Dialogs;
using Prism.Mvvm;
using ProxyManager.Core.Services;

namespace ProxyManager.Modules.Rules.ViewModels;

public sealed class SelectProcessDialogViewModel : BindableBase, IDialogAware
{
    private string? _selectedProcess;

    public ObservableCollection<string> Processes { get; }

    public string? SelectedProcess
    {
        get => _selectedProcess;
        set => SetProperty(ref _selectedProcess, value);
    }

    public SelectProcessDialogViewModel(IProcessMonitorService processMonitorService)
    {
        Processes = new ObservableCollection<string>(processMonitorService.GetRunningProcessNames());
    }

    public DialogCloseListener RequestClose { get; }

    public bool CanCloseDialog() => true;

    public void OnDialogClosed()
    {
    }

    public void OnDialogOpened(IDialogParameters parameters)
    {
    }
}
