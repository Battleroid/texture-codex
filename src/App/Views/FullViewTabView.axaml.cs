using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using TextureCodex.App.Controls;
using TextureCodex.App.Services;
using TextureCodex.App.ViewModels;

namespace TextureCodex.App.Views;

public partial class FullViewTabView : UserControl
{
    public FullViewTabView() => InitializeComponent();

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Viewer.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Viewer.ZoomBy(1 / 1.25);
    private void OnFit(object? sender, RoutedEventArgs e) => Viewer.Fit();
    private void OnActual(object? sender, RoutedEventArgs e) => Viewer.ActualSize();

    private void OnMemberAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control { DataContext: TextureTile tile }) ThumbLoader.Request(tile);
    }

    private void OnMemberClicked(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TextureTile tile } && DataContext is FullViewTabViewModel vm)
            vm.SwitchTo(tile);
    }
}
