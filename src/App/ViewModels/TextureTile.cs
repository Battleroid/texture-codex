using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Tiger;

namespace TextureCodex.App.ViewModels;

/// <summary>One texture in the grid. Thumbnail + header metadata fill in lazily when the tile
/// is realized (mirrors Audio Codex's SoundRow lazy preview).</summary>
public sealed partial class TextureTile : ObservableObject
{
    public TextureEntry Entry { get; }
    public int Ordinal { get; set; }

    public string TagId => Entry.TagId;
    public string PackageName => Entry.PackageName;
    public string Category => Entry.Category;

    [ObservableProperty] private Bitmap? _thumb;
    [ObservableProperty] private string _caption = "";       // dims + format, once known
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _failed;

    public bool LoadRequested;

    public TextureTile(TextureEntry e) { Entry = e; }

    // Selection border: accent when selected, faint otherwise.
    public IBrush SelBrush => IsSelected ? Accent : Transparent;
    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(SelBrush));

    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#c8f000"));
    private static readonly IBrush Transparent = Brushes.Transparent;
}
