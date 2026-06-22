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

    private readonly List<TextureTile> _all = new();
    private readonly List<TextureTile> _filtered = new();
    private readonly HashSet<TextureTile> _selected = new();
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

    // Preview panel.
    [ObservableProperty] private TextureTile? _selectedTile;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private Bitmap? _previewBitmap;
    [ObservableProperty] private string _selTagId = "";
    [ObservableProperty] private string _selFormat = "";
    [ObservableProperty] private string _selDimensions = "";
    [ObservableProperty] private string _selArray = "";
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
        foreach (TextureEntry e in mgr.Textures.OrderBy(t => t.Category).ThenBy(t => t.TagHash))
            _all.Add(new TextureTile(e));
        RebuildGroups();
        ApplyFilter();
        OnPropertyChanged(nameof(HasTextures));
    }

    partial void OnGroupByChanged(string value) { RebuildGroups(); ApplyFilter(); }
    partial void OnSelectedGroupChanged(GroupOption? value) => ApplyFilter();
    partial void OnSearchTextChanged(string value) => DebounceFilter();

    private void RebuildGroups()
    {
        Func<TextureTile, string> key = GroupBy == "Package" ? (t => t.PackageName) : (t => t.Category);
        var groups = _all.GroupBy(key)
            .Select(g => new GroupOption { Key = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).ToList();
        groups.Insert(0, new GroupOption { Key = "", Count = _all.Count });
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

        IEnumerable<TextureTile> seq = _all;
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
        ResultCountText = $"{_filtered.Count:N0} textures";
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
        SetPreview(tile);
        UpdateSelectionInfo();
    }

    private void ClearSelection()
    {
        foreach (var t in _selected) t.IsSelected = false;
        _selected.Clear();
    }

    private void UpdateSelectionInfo() =>
        SelectionInfo = _selected.Count > 0 ? $"{_selected.Count} selected" : "";

    public IReadOnlyList<TextureEntry> SelectedEntries =>
        (_selected.Count > 0 ? _selected.AsEnumerable() : (SelectedTile != null ? new[] { SelectedTile } : Enumerable.Empty<TextureTile>()))
        .Select(t => t.Entry).ToList();
    public IReadOnlyList<TextureEntry> ListedEntries => _filtered.Select(t => t.Entry).ToList();
    public IReadOnlyList<TextureEntry> AllEntries => _all.Select(t => t.Entry).ToList();

    // ---- preview ----

    private int _previewToken;
    private void SetPreview(TextureTile tile)
    {
        HasSelection = true;
        SelTagId = tile.TagId;
        SelPackage = tile.PackageName;
        SelCategory = tile.Category;
        PreviewBitmap = null;
        int token = ++_previewToken;

        TextureEntry e = tile.Entry;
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
                    SelArray = h.ArraySize.ToString();
                    SelSize = $"{h.DataSize / 1024.0:N0} KB";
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
        if (SelectedTile != null) OpenRequested?.Invoke(SelectedTile.Entry);
    }

    public void OpenTile(TextureTile tile) => OpenRequested?.Invoke(tile.Entry);

    [RelayCommand]
    private async Task ExportSelected()
    {
        var list = SelectedEntries;
        if (list.Count > 0 && ExportRequested != null) await ExportRequested(list, "selected");
    }
}
