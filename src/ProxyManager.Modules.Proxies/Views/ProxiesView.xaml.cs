using System.Windows.Controls;
using System.ComponentModel;
using ProxyManager.Modules.Proxies.ViewModels;

namespace ProxyManager.Modules.Proxies.Views;

public partial class ProxiesView : UserControl
{
    public ProxiesView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void PasswordBox_OnPasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is ProxiesViewModel viewModel && sender is PasswordBox passwordBox)
        {
            viewModel.Password = passwordBox.Password;
        }
    }

    private void OnDataContextChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyPropertyChanged oldViewModel)
        {
            oldViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (e.NewValue is INotifyPropertyChanged newViewModel)
        {
            newViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProxiesViewModel.Password)
            && DataContext is ProxiesViewModel { Password.Length: 0 }
            && ProxyPasswordBox.Password.Length > 0)
        {
            ProxyPasswordBox.Password = "";
        }
    }
}
