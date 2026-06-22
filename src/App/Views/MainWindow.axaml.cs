using Avalonia.Controls;
using Avalonia.Interactivity;
using TextureCodex.App.ViewModels;

namespace TextureCodex.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    protected override void OnClosed(System.EventArgs e)
    {
        (DataContext as MainWindowViewModel)?.OnClosing();
        base.OnClosed(e);
    }

    private void OnSettings(object? sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow { DataContext = DataContext };
        win.ShowDialog(this);
    }

    private void OnCloseTab(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TabItemViewModel tab } && DataContext is MainWindowViewModel vm)
            vm.CloseTabCommand.Execute(tab);
    }
}
