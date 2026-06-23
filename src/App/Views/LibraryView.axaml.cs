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
        if (sender is not Control { DataContext: TextureTile tile } c) return;
        var props = e.GetCurrentPoint(c).Properties;
        if (props.IsMiddleButtonPressed)        // middle-click opens in a new tab
        {
            Vm?.OpenTile(tile);
            e.Handled = true;
            return;
        }
        var m = e.KeyModifiers;
        bool ctrl = (m & KeyModifiers.Control) != 0;
        bool shift = (m & KeyModifiers.Shift) != 0;
        Vm?.HandleTileClick(tile, ctrl, shift);
    }

    private void OnTileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: TextureTile tile }) Vm?.OpenTile(tile);
    }

    // Click a map in the preview strip: show it in the big preview; middle-click opens it in a tab.
    private void OnMemberPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: TextureTile member } mc) return;
        if (e.GetCurrentPoint(mc).Properties.IsMiddleButtonPressed)
            Vm?.OpenTile(member);
        else
            Vm?.PreviewMember(member);
    }
}
