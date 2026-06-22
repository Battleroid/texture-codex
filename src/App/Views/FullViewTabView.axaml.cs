using Avalonia.Controls;
using Avalonia.Interactivity;
using TextureCodex.App.Controls;

namespace TextureCodex.App.Views;

public partial class FullViewTabView : UserControl
{
    public FullViewTabView() => InitializeComponent();

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Viewer.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Viewer.ZoomBy(1 / 1.25);
    private void OnFit(object? sender, RoutedEventArgs e) => Viewer.Fit();
    private void OnActual(object? sender, RoutedEventArgs e) => Viewer.ActualSize();
}
