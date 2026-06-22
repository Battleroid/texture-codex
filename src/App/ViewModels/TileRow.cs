using System.Collections.Generic;

namespace TextureCodex.App.ViewModels;

/// <summary>A horizontal row of tiles. Rows are the virtualization unit (a ListBox with a
/// VirtualizingStackPanel realizes only on-screen rows; Avalonia 12 has no virtualizing wrap panel).</summary>
public sealed class TileRow
{
    public List<TextureTile> Tiles { get; }
    public TileRow(List<TextureTile> tiles) { Tiles = tiles; }
}
