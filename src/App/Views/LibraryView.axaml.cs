using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using TextureCodex.App.ViewModels;

namespace TextureCodex.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private LibraryViewModel? Vm => DataContext as LibraryViewModel;

    private void OnGridSizeChanged(object? sender, SizeChangedEventArgs e) => Vm?.SetViewportWidth(e.NewSize.Width);

    private void OnTileAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control { DataContext: TextureTile tile }) Vm?.RequestThumb(tile);
    }

    private void OnTilePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: TextureTile tile }) return;
        var m = e.KeyModifiers;
        bool ctrl = (m & KeyModifiers.Control) != 0;
        bool shift = (m & KeyModifiers.Shift) != 0;
        Vm?.HandleTileClick(tile, ctrl, shift);
    }

    private void OnTileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: TextureTile tile }) Vm?.OpenTile(tile);
    }
}
