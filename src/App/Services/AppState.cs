using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Media.Imaging;
using Tiger;

namespace TextureCodex.App.Services;

public sealed class AppConfig
{
    public string? GameDir { get; set; }
    public string? ExportDir { get; set; }
    public string ExportFormat { get; set; } = "png";   // "png" | "both" (png + dds)
    public string PreviewBg { get; set; } = "checker";  // "checker" or a "#RRGGBB" colour
}

/// <summary>Holds configuration, the texture manager, and decode caches (singleton).</summary>
public sealed class AppState
{
    public static AppState Instance { get; } = new();

    public AppConfig Config { get; private set; } = new();
    public TextureManager? Manager { get; private set; }
    public ThumbCache ThumbCache { get; }
    public AssetGroups? Groups { get; private set; }

    private readonly string _configPath;
    private readonly string _appData;
    public const int ThumbSize = 256;

    // Small in-memory LRU of full-res bitmaps for the preview/full-view.
    private readonly object _lruLock = new();
    private readonly LinkedList<(string key, Bitmap bmp)> _lru = new();
    private readonly Dictionary<string, LinkedListNode<(string key, Bitmap bmp)>> _lruMap = new();
    private const int LruCap = 16;

    private AppState()
    {
        string appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TextureCodex");
        Directory.CreateDirectory(appData);
        _appData = appData;
        _configPath = Path.Combine(appData, "config.json");
        ThumbCache = new ThumbCache(Path.Combine(appData, "thumb-cache.bin"));
        ThumbCache.Load();
        Load();
    }

    public string PackagesDir => Path.Combine(Config.GameDir ?? "", "packages");
    public string OodleDll => Path.Combine(Config.GameDir ?? "", "bin", "x64", "oo2core_9_win64.dll");
    public bool GameDirValid => !string.IsNullOrEmpty(Config.GameDir) &&
        Directory.Exists(PackagesDir) && File.Exists(OodleDll);

    public string EffectiveExportDir => !string.IsNullOrEmpty(Config.ExportDir)
        ? Config.ExportDir!
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "TextureCodex");

    public void Load()
    {
        try
        {
            if (File.Exists(_configPath))
                Config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(_configPath)) ?? new();
        }
        catch { Config = new(); }

        if (string.IsNullOrEmpty(Config.GameDir))
        {
            string guess = @"A:\Steam\steamapps\common\Marathon";
            if (Directory.Exists(guess)) Config.GameDir = guess;
        }
    }

    private readonly object _saveLock = new();
    public void Save()
    {
        lock (_saveLock)
        {
            try
            {
                JsonObject root;
                try
                {
                    root = File.Exists(_configPath)
                        ? JsonNode.Parse(File.ReadAllText(_configPath)) as JsonObject ?? new()
                        : new();
                }
                catch { root = new(); }
                root["GameDir"] = Config.GameDir;
                root["ExportDir"] = Config.ExportDir;
                root["ExportFormat"] = Config.ExportFormat;
                root["PreviewBg"] = Config.PreviewBg;
                File.WriteAllText(_configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }

    public void SetGameDir(string dir) { Config.GameDir = dir; Save(); }
    public void SetExportDir(string? dir) { Config.ExportDir = dir; Save(); }
    public void SetExportFormat(string fmt) { Config.ExportFormat = fmt; Save(); }
    public void SetPreviewBg(string bg) { Config.PreviewBg = bg; Save(); }

    /// <summary>Build (or rebuild) the texture manager + index. Call off the UI thread.</summary>
    public TextureManager BuildIndex(Action<double, string> progress)
    {
        var mgr = new TextureManager(PackagesDir, OodleDll);
        mgr.Index(progress);
        Manager = mgr;
        Groups = null;
        return mgr;
    }

    /// <summary>Load asset groups from cache, or compute (material scan) + persist. Off-thread.</summary>
    public AssetGroups BuildOrLoadGroups(Action<double, string> progress)
    {
        if (Manager == null) return AssetGroups.Empty;
        string path = Path.Combine(_appData, "groups.bin");
        AssetGroups? cached = GroupCache.TryLoad(path, Manager.Textures.Count);
        if (cached != null) { Groups = cached; return cached; }
        AssetGroups g = Manager.BuildGroups(progress);
        GroupCache.Save(path, g, Manager.Textures.Count);
        Groups = g;
        return g;
    }

    public string CacheKey(TextureEntry t) => $"{t.TagId}:{t.Size}";

    /// <summary>Thumbnail PNG bytes for a texture: cache-first, else decode + downscale + encode.</summary>
    public byte[]? GetThumbnailPng(TextureEntry t)
    {
        string key = CacheKey(t);
        if (ThumbCache.TryGet(key, out var png)) return png;
        if (Manager == null) return null;
        var dec = Manager.DecodeThumb(t, ThumbSize);   // decode a small mip, not the full top mip
        if (dec == null) return null;
        var (rgba, w, h) = dec.Value;
        byte[] thumb = ImageUtil.EncodeThumbPng(rgba, w, h, ThumbSize);
        ThumbCache.Set(key, thumb);
        return thumb;
    }

    /// <summary>Full-resolution bitmap for the preview/full view (in-memory LRU).</summary>
    public Bitmap? GetFullBitmap(TextureEntry t)
    {
        string key = CacheKey(t);
        lock (_lruLock)
        {
            if (_lruMap.TryGetValue(key, out var node))
            {
                _lru.Remove(node); _lru.AddFirst(node);
                return node.Value.bmp;
            }
        }
        if (Manager == null) return null;
        var dec = Manager.Decode(t);
        if (dec == null) return null;
        var (rgba, w, h) = dec.Value;
        Bitmap bmp = ImageUtil.FromRgba(rgba, w, h);
        lock (_lruLock)
        {
            if (!_lruMap.ContainsKey(key))
            {
                var node = _lru.AddFirst((key, bmp));
                _lruMap[key] = node;
                while (_lru.Count > LruCap)
                {
                    var last = _lru.Last!;
                    _lru.RemoveLast();
                    _lruMap.Remove(last.Value.key);
                    last.Value.bmp.Dispose();
                }
            }
        }
        return bmp;
    }

    public void FlushCaches() => ThumbCache.Flush();
}
