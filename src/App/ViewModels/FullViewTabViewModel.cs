using System;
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
    public TextureEntry Entry { get; }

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
    [ObservableProperty] private string _exportStatus = "";
    [ObservableProperty] private bool _loading = true;

    public string PackageName => Entry.PackageName;
    public string CategoryText => Entry.Category;
    public string TagId => Entry.TagId;

    public FullViewTabViewModel(TextureEntry e)
    {
        Entry = e;
        Title = e.TagId;
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        var st = AppState.Instance;
        await Task.Run(() =>
        {
            try
            {
                if (st.Manager == null) return;
                byte[]? pixels = st.Manager.ReadPixels(Entry, out TexHeader h);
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
                    _alpha = alpha; _opaque = opaque;
                    FormatName = h.FormatName;
                    Dimensions = $"{h.Width} × {h.Height}";
                    SizeText = $"{h.DataSize / 1024.0:N0} KB";
                    AlphaInfo = hasAlpha ? "has alpha" : "opaque";
                    if (!hasAlpha) ShowAlpha = false;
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
        string? path = await Task.Run(() => TextureExporter.ExportOne(st.Manager, Entry, dir, dds));
        ExportStatus = path != null ? $"Saved to {dir}" : "Export failed";
    }
}
