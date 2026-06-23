using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TextureCodex.App.Controls;
using TextureCodex.App.Services;
using Tiger;

namespace TextureCodex.App.ViewModels;

public sealed partial class FullViewTabViewModel : TabItemViewModel
{
    private TextureEntry _entry;
    public TextureEntry Entry => _entry;

    private Bitmap? _alpha;
    private Bitmap? _opaque;

    [ObservableProperty] private Bitmap? _currentBitmap;
    [ObservableProperty] private bool _showAlpha = true;
    [ObservableProperty] private CheckerMode _bgMode = CheckerMode.Checkerboard;
    [ObservableProperty] private Color _bgColor = Color.Parse("#202024");

    [ObservableProperty] private string _formatName = "";
    [ObservableProperty] private string _dimensions = "";
    [ObservableProperty] private string _sizeText = "";
    [ObservableProperty] private string _alphaInfo = "";
    [ObservableProperty] private string _kind = "";
    [ObservableProperty] private string _mips = "";
    [ObservableProperty] private string _colorSpace = "";
    [ObservableProperty] private string _exportStatus = "";
    [ObservableProperty] private bool _loading = true;

    // Sibling textures from the same asset group (for the in-tab switcher).
    [ObservableProperty] private ObservableCollection<TextureTile> _memberTiles = new();
    [ObservableProperty] private bool _hasSiblings;

    public string PackageName => Entry.PackageName;
    public string CategoryText => Entry.Category;
    public string TagId => Entry.TagId;

    public FullViewTabViewModel(TextureEntry e)
    {
        _entry = e;
        Title = e.TagId;
        ApplyDefaultBg();
        ResolveSiblings();
        _ = LoadAsync();
    }

    private void ApplyDefaultBg()
    {
        string bg = AppState.Instance.Config.PreviewBg;
        if (string.IsNullOrEmpty(bg) || bg == "checker") { BgMode = CheckerMode.Checkerboard; return; }
        try { BgColor = Color.Parse(bg); BgMode = CheckerMode.Solid; }
        catch { BgMode = CheckerMode.Checkerboard; }
    }

    private void ResolveSiblings()
    {
        var st = AppState.Instance;
        var groups = st.Groups;
        var byTag = st.Manager?.ByTag;
        if (groups == null || byTag == null || !groups.GroupOf.TryGetValue(_entry.TagHash, out int gi)) return;
        var members = groups.Groups[gi].Select(h => byTag.GetValueOrDefault(h)).Where(x => x != null).Select(x => x!).ToList();
        if (members.Count <= 1) return;
        MemberTiles = new ObservableCollection<TextureTile>(members.Select(m => new TextureTile(m)));
        HasSiblings = true;
        UpdateMemberSelection();
    }

    /// <summary>Switch the tab to a different texture from the same asset group (keeps bg/zoom prefs).</summary>
    public void SwitchTo(TextureTile member)
    {
        if (member.Entry.TagHash == _entry.TagHash) return;
        _entry = member.Entry;
        Title = _entry.TagId;
        OnPropertyChanged(nameof(Entry));
        OnPropertyChanged(nameof(TagId));
        OnPropertyChanged(nameof(PackageName));
        OnPropertyChanged(nameof(CategoryText));
        UpdateMemberSelection();
        _ = LoadAsync();
    }

    private void UpdateMemberSelection()
    {
        foreach (var t in MemberTiles) t.IsSelected = t.Entry.TagHash == _entry.TagHash;
    }

    private async Task LoadAsync()
    {
        Loading = true;
        CurrentBitmap = null;
        TextureEntry e = _entry;
        var st = AppState.Instance;
        await Task.Run(() =>
        {
            try
            {
                if (st.Manager == null) return;
                byte[]? pixels = st.Manager.ReadPixels(e, out TexHeader h);
                if (pixels == null) return;
                byte[]? rgba = TigerTexture.DecodeRgba(h, pixels);
                if (rgba == null) return;

                bool hasAlpha = false;
                for (int i = 3; i < rgba.Length; i += 4) { if (rgba[i] != 255) { hasAlpha = true; break; } }
                var alpha = ImageUtil.FromRgba(rgba, h.Width, h.Height);

                Bitmap opaque;
                if (hasAlpha)
                {
                    var rgb = (byte[])rgba.Clone();
                    for (int i = 3; i < rgb.Length; i += 4) rgb[i] = 255;
                    opaque = ImageUtil.FromRgba(rgb, h.Width, h.Height);
                }
                else opaque = ImageUtil.FromRgba(rgba, h.Width, h.Height);

                Dispatcher.UIThread.Post(() =>
                {
                    if (e.TagHash != _entry.TagHash) return;     // user switched again mid-decode
                    _alpha = alpha; _opaque = opaque;
                    FormatName = h.FormatName;
                    Dimensions = $"{h.Width} × {h.Height}";
                    SizeText = $"{h.DataSize / 1024.0:N0} KB";
                    AlphaInfo = hasAlpha ? "has alpha" : "opaque";
                    Kind = h.Kind;
                    Mips = h.MipCount.ToString();
                    ColorSpace = h.ColorSpace;
                    ShowAlpha = hasAlpha;
                    UpdateCurrent();
                    Loading = false;
                });
            }
            catch { Dispatcher.UIThread.Post(() => Loading = false); }
        });
    }

    partial void OnShowAlphaChanged(bool value) => UpdateCurrent();
    private void UpdateCurrent() => CurrentBitmap = ShowAlpha ? _alpha : _opaque;

    [RelayCommand] private void ToggleAlpha() => ShowAlpha = !ShowAlpha;

    [RelayCommand] private void SetChecker() => BgMode = CheckerMode.Checkerboard;

    [RelayCommand]
    private void SetBg(string hex)
    {
        BgMode = CheckerMode.Solid;
        BgColor = Color.Parse(hex);
    }

    [RelayCommand]
    private async Task Export()
    {
        var st = AppState.Instance;
        if (st.Manager == null) return;
        ExportStatus = "Exporting…";
        string dir = st.EffectiveExportDir;
        bool dds = st.Config.ExportFormat == "both";
        TextureEntry e = _entry;
        string? path = await Task.Run(() => TextureExporter.ExportOne(st.Manager, e, dir, dds));
        ExportStatus = path != null ? $"Saved to {dir}" : "Export failed";
    }
}
