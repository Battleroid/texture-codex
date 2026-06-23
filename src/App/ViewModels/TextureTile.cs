using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Tiger;

namespace TextureCodex.App.ViewModels;

/// <summary>A grid unit: either a single texture or an asset group (primary + members).
/// Thumbnail + header metadata fill in lazily when the tile is realized.</summary>
public sealed partial class TextureTile : ObservableObject
{
    public TextureEntry Entry { get; }                       // the texture, or a group's primary
    public IReadOnlyList<TextureEntry>? Members { get; }      // null for singles
    public IReadOnlyList<TextureTile> MemberTiles { get; }    // strip tiles (singles), groups only
    public int Ordinal { get; set; }

    public bool IsGroup => Members is { Count: > 1 };
    public int Count => Members?.Count ?? 1;
    public string CountText => IsGroup ? Count.ToString() : "";

    public string TagId => Entry.TagId;
    public string PackageName => Entry.PackageName;
    public string Category => Entry.Category;

    [ObservableProperty] private Bitmap? _thumb;
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _failed;

    public bool LoadRequested;

    public TextureTile(TextureEntry e)
    {
        Entry = e;
        MemberTiles = System.Array.Empty<TextureTile>();
    }

    public TextureTile(IReadOnlyList<TextureEntry> members)
    {
        Members = members;
        Entry = members[0];                                  // primary (groups are ordered primary-first)
        MemberTiles = members.Select(m => new TextureTile(m)).ToList();
    }

    public IBrush SelBrush => IsSelected ? Accent : Transparent;
    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(SelBrush));

    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#c8f000"));
    private static readonly IBrush Transparent = Brushes.Transparent;
}
