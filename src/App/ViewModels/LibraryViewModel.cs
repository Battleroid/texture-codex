using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TextureCodex.App.Services;
using Tiger;

namespace TextureCodex.App.ViewModels;

public sealed partial class LibraryViewModel : TabItemViewModel
{
    public override bool CanClose => false;

    public LibraryViewModel() { Title = "Library"; }

    // Callbacks wired by MainWindowViewModel.
    public Action<TextureEntry>? OpenRequested;
    public Func<IReadOnlyList<TextureEntry>, string, Task>? ExportRequested;

    private readonly List<TextureTile> _all = new();      // flat: one tile per texture
    private readonly List<TextureTile> _units = new();     // current display units (flat or grouped)
    private readonly List<TextureTile> _filtered = new();
    private readonly HashSet<TextureTile> _selected = new();
    private AssetGroups? _assetGroups;
    private int _anchorIndex = -1;
    private int _columns = 6;
    public const double TileTotalWidth = 158 + 8;   // tile + spacing

    [ObservableProperty] private ObservableCollection<TileRow> _rows = new();
    public List<string> GroupByOptions { get; } = new() { "Category", "Package" };
    [ObservableProperty] private string _groupBy = "Category";
    [ObservableProperty] private ObservableCollection<GroupOption> _groups = new();
    [ObservableProperty] private GroupOption? _selectedGroup;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _resultCountText = "";
    [ObservableProperty] private string _selectionInfo = "";
    [ObservableProperty] private bool _groupByAsset;
    [ObservableProperty] private bool _groupingReady;

    // Preview panel.
    [ObservableProperty] private TextureTile? _selectedTile;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _isGroupSelected;
    [ObservableProperty] private ObservableCollection<TextureTile> _previewMembers = new();
    [ObservableProperty] private Bitmap? _previewBitmap;
    [ObservableProperty] private string _selTagId = "";
    [ObservableProperty] private string _selFormat = "";
    [ObservableProperty] private string _selDimensions = "";
    [ObservableProperty] private string _selKind = "";
    [ObservableProperty] private string _selMips = "";
    [ObservableProperty] private string _selColorSpace = "";
    [ObservableProperty] private string _selSize = "";
    [ObservableProperty] private string _selPackage = "";
    [ObservableProperty] private string _selCategory = "";
    [ObservableProperty] private string _selSource = "";

    public bool HasTextures => _all.Count > 0;

    /// <summary>Replace the catalogue from a freshly indexed manager.</summary>
    public void SetTextures(TextureManager mgr)
    {
        _all.Clear();
        _selected.Clear();
        _assetGroups = null;
        GroupingReady = false;
        foreach (TextureEntry e in mgr.Textures.OrderBy(t => t.Category).ThenBy(t => t.TagHash))
            _all.Add(new TextureTile(e));
        BuildUnits();
        RebuildGroups();
        ApplyFilter();
        OnPropertyChanged(nameof(HasTextures));
    }

    /// <summary>Supply computed asset groups (enables the Group-by-asset toggle).</summary>
    public void SetGroups(AssetGroups groups)
    {
        _assetGroups = groups;
        GroupingReady = groups.Groups.Count > 0;
        if (GroupByAsset) { BuildUnits(); RebuildGroups(); ApplyFilter(); }
    }

    partial void OnGroupByAssetChanged(bool value) { BuildUnits(); RebuildGroups(); ApplyFilter(); }
    partial void OnGroupByChanged(string value) { RebuildGroups(); ApplyFilter(); }
    partial void OnSelectedGroupChanged(GroupOption? value) => ApplyFilter();
    partial void OnSearchTextChanged(string value) => DebounceFilter();

    /// <summary>Rebuild display units: flat textures, or asset groups + ungrouped singles.</summary>
    private void BuildUnits()
    {
        _units.Clear();
        if (!GroupByAsset || _assetGroups is not { Groups.Count: > 0 } ag)
        {
            _units.AddRange(_all);
            return;
        }
        var byTag = AppState.Instance.Manager?.ByTag;
        if (byTag == null) { _units.AddRange(_all); return; }

        // One unit per group (members resolved from taghashes), plus singles for ungrouped textures.
        foreach (uint[] g in ag.Groups)
        {
            var members = g.Select(h => byTag.GetValueOrDefault(h)).Where(e => e != null).Select(e => e!).ToList();
            if (members.Count >= 2) _units.Add(new TextureTile(members));
            else if (members.Count == 1) _units.Add(new TextureTile(members[0]));
        }
        foreach (TextureTile t in _all)
            if (!ag.GroupOf.ContainsKey(t.Entry.TagHash)) _units.Add(t);

        _units.Sort((a, b) =>
        {
            int c = string.CompareOrdinal(a.Category, b.Category);
            return c != 0 ? c : a.Entry.TagHash.CompareTo(b.Entry.TagHash);
        });
    }

    private void RebuildGroups()
    {
        Func<TextureTile, string> key = GroupBy == "Package" ? (t => t.PackageName) : (t => t.Category);
        var groups = _units.GroupBy(key)
            .Select(g => new GroupOption { Key = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).ToList();
        groups.Insert(0, new GroupOption { Key = "", Count = _units.Count });
        Groups = new ObservableCollection<GroupOption>(groups);
        SelectedGroup = Groups.FirstOrDefault();
    }

    private CancellationTokenSource? _debounce;
    private void DebounceFilter()
    {
        _debounce?.Cancel();
        var cts = new CancellationTokenSource();
        _debounce = cts;
        Task.Delay(180, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled) Dispatcher.UIThread.Post(ApplyFilter);
        }, TaskScheduler.Default);
    }

    private void ApplyFilter()
    {
        string q = SearchText?.Trim() ?? "";
        string groupKey = SelectedGroup?.Key ?? "";
        bool byPackage = GroupBy == "Package";

        IEnumerable<TextureTile> seq = _units;
        if (groupKey.Length > 0)
            seq = seq.Where(t => (byPackage ? t.PackageName : t.Category) == groupKey);
        if (q.Length > 0)
            seq = seq.Where(t =>
                t.TagId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                t.PackageName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                t.Category.Contains(q, StringComparison.OrdinalIgnoreCase));

        _filtered.Clear();
        _filtered.AddRange(seq);
        for (int i = 0; i < _filtered.Count; i++) _filtered[i].Ordinal = i + 1;
        int texCount = _filtered.Sum(t => t.Count);
        ResultCountText = GroupByAsset ? $"{_filtered.Count:N0} units · {texCount:N0} textures" : $"{_filtered.Count:N0} textures";
        RebuildRows();
        UpdateSelectionInfo();
    }

    /// <summary>Called by the view on resize so the grid reflows to the available width.</summary>
    public void SetViewportWidth(double width)
    {
        int cols = Math.Max(1, (int)((width - 8) / TileTotalWidth));
        if (cols == _columns) return;
        _columns = cols;
        RebuildRows();
    }

    private void RebuildRows()
    {
        var rows = new List<TileRow>();
        for (int i = 0; i < _filtered.Count; i += _columns)
            rows.Add(new TileRow(_filtered.GetRange(i, Math.Min(_columns, _filtered.Count - i))));
        Rows = new ObservableCollection<TileRow>(rows);
    }

    // ---- selection ----

    public void RequestThumb(TextureTile tile) => ThumbLoader.Request(tile);

    public void HandleTileClick(TextureTile tile, bool ctrl, bool shift)
    {
        int idx = _filtered.IndexOf(tile);
        if (shift && _anchorIndex >= 0 && _anchorIndex < _filtered.Count && idx >= 0)
        {
            ClearSelection();
            int a = Math.Min(_anchorIndex, idx), b = Math.Max(_anchorIndex, idx);
            for (int i = a; i <= b; i++) { _filtered[i].IsSelected = true; _selected.Add(_filtered[i]); }
        }
        else if (ctrl)
        {
            tile.IsSelected = !tile.IsSelected;
            if (tile.IsSelected) _selected.Add(tile); else _selected.Remove(tile);
            _anchorIndex = idx;
        }
        else
        {
            ClearSelection();
            tile.IsSelected = true;
            _selected.Add(tile);
            _anchorIndex = idx;
        }

        SelectedTile = tile;
        SelectUnit(tile);
        UpdateSelectionInfo();
    }

    private void ClearSelection()
    {
        foreach (var t in _selected) t.IsSelected = false;
        _selected.Clear();
    }

    private void UpdateSelectionInfo() =>
        SelectionInfo = _selected.Count > 0 ? $"{_selected.Count} selected" : "";

    // Export expands group units to their member textures.
    private static IEnumerable<TextureEntry> Expand(TextureTile t) => t.Members ?? new[] { t.Entry };
    public IReadOnlyList<TextureEntry> SelectedEntries =>
        (_selected.Count > 0 ? _selected.AsEnumerable() : (SelectedTile != null ? new[] { SelectedTile } : Enumerable.Empty<TextureTile>()))
        .SelectMany(Expand).Distinct().ToList();
    public IReadOnlyList<TextureEntry> ListedEntries => _filtered.SelectMany(Expand).Distinct().ToList();
    public IReadOnlyList<TextureEntry> AllEntries => _all.Select(t => t.Entry).ToList();

    // ---- preview ----

    private int _previewToken;
    private TextureEntry? _previewEntry;

    private void SelectUnit(TextureTile tile)
    {
        IsGroupSelected = tile.IsGroup;
        PreviewMembers = tile.IsGroup
            ? new ObservableCollection<TextureTile>(tile.MemberTiles)
            : new ObservableCollection<TextureTile>();
        SetPreviewEntry(tile.Entry, tile);
    }

    /// <summary>Show a specific texture (the unit's primary, or a clicked member) in the preview.</summary>
    public void PreviewMember(TextureTile member) => SetPreviewEntry(member.Entry, SelectedTile);

    private void SetPreviewEntry(TextureEntry e, TextureTile? owner)
    {
        HasSelection = true;
        _previewEntry = e;
        SelTagId = e.TagId;
        SelPackage = e.PackageName;
        SelCategory = (owner ?? SelectedTile)?.Category ?? e.Category;
        PreviewBitmap = null;
        int token = ++_previewToken;

        Task.Run(() =>
        {
            var st = AppState.Instance;
            if (st.Manager == null) return;
            try
            {
                TexHeader h = st.Manager.LoadHeader(e);
                Bitmap? bmp = st.GetFullBitmap(e);
                Dispatcher.UIThread.Post(() =>
                {
                    if (token != _previewToken) return;     // a newer selection won
                    SelFormat = h.FormatName;
                    SelDimensions = $"{h.Width} × {h.Height}";
                    SelKind = h.Kind;
                    SelMips = h.MipCount.ToString();
                    SelColorSpace = h.ColorSpace;
                    SelSize = $"{h.DataSize / 1024.0:N0} KB  ·  {h.BitsPerPixel} bpp";
                    SelSource = h.HasExternalBuffer ? "buffer" : "inline";
                    PreviewBitmap = bmp;
                });
            }
            catch { }
        });
    }

    [RelayCommand]
    private void OpenSelected()
    {
        if (_previewEntry != null) OpenRequested?.Invoke(_previewEntry);
        else if (SelectedTile != null) OpenRequested?.Invoke(SelectedTile.Entry);
    }

    public void OpenTile(TextureTile tile) => OpenRequested?.Invoke(tile.Entry);

    [RelayCommand]
    private async Task ExportSelected()
    {
        var list = SelectedEntries;
        if (list.Count > 0 && ExportRequested != null) await ExportRequested(list, "selected");
    }
}
