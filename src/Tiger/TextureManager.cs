namespace Tiger;

public sealed class TextureEntry
{
    public uint TagHash { get; set; }
    public uint Reference { get; set; }     // entry-table reference -> the pixel-data buffer tag
    public ushort PkgId { get; set; }
    public int Index { get; set; }
    public uint Size { get; set; }
    public string PackageName { get; set; } = "";
    public TigerPackage Package { get; set; } = null!;

    // Filled lazily from the header (TextureManager.LoadHeader).
    public TexHeader? Header { get; set; }

    public string TagId => $"{TagHash:X8}";
    public string DisplayName => TagId;

    /// <summary>Category derived from the package name, e.g. w64_sr_gear_014e -> "sr_gear".</summary>
    public string Category => DeriveCategory(PackageName);

    public static string DeriveCategory(string pkgName)
    {
        string s = pkgName.StartsWith("w64_") ? pkgName[4..] : pkgName;
        // Drop the trailing _<hex id> (and an optional _en/_unp suffix before it).
        int i = s.LastIndexOf('_');
        if (i > 0)
        {
            string tail = s[(i + 1)..];
            if (tail.Length > 0 && tail.All(c => Uri.IsHexDigit(c))) s = s[..i];
        }
        return s.Length == 0 ? pkgName : s;
    }
}

/// <summary>Indexes Marathon packages and exposes the texture catalogue (mirrors PackageManager).</summary>
public sealed class TextureManager
{
    public string PackagesDir { get; }
    public List<TextureEntry> Textures { get; } = new();
    public int PackageCount { get; private set; }

    private readonly Dictionary<ushort, TigerPackage> _byId = new();
    // tag hash -> (package, entry index), for resolving the large pixel buffer referenced @0x3C.
    private readonly Dictionary<uint, (TigerPackage pkg, int idx)> _byHash = new();

    public TextureManager(string packagesDir, string oodleDll)
    {
        PackagesDir = packagesDir;
        Oodle.Initialize(oodleDll);
    }

    /// <summary>Scan all packages and build the texture catalogue. Reports progress 0..1.</summary>
    public void Index(Action<double, string>? progress = null)
    {
        string[] files = Directory.GetFiles(PackagesDir, "*.pkg");
        var best = new Dictionary<ushort, (TigerPackage pkg, int count)>();
        int done = 0;
        foreach (string f in files)
        {
            done++;
            TigerPackage pkg;
            try { pkg = new TigerPackage(f); } catch { continue; }
            progress?.Invoke(done / (double)files.Length * 0.7, $"Reading {Path.GetFileName(f)}");
            if (!best.TryGetValue(pkg.PkgId, out var cur) || pkg.Entries.Count > cur.count)
                best[pkg.PkgId] = (pkg, pkg.Entries.Count);
        }

        _byId.Clear(); _byHash.Clear(); Textures.Clear();
        int gi = 0;
        foreach (var (pkgId, (pkg, _)) in best)
        {
            gi++;
            if (gi % 8 == 0) progress?.Invoke(0.7 + gi / (double)best.Count * 0.3, $"Indexing {pkg.Name}");
            _byId[pkgId] = pkg;
            for (int i = 0; i < pkg.Entries.Count; i++)
            {
                _byHash[pkg.TagHash(i)] = (pkg, i);
                Entry e = pkg.Entries[i];
                if (!TigerTexture.IsTextureHeader(e)) continue;
                Textures.Add(new TextureEntry
                {
                    TagHash = pkg.TagHash(i),
                    Reference = e.Reference,
                    PkgId = pkgId,
                    Index = i,
                    Size = e.FileSize,
                    PackageName = pkg.Name,
                    Package = pkg,
                });
            }
        }
        PackageCount = best.Count;
        progress?.Invoke(1.0, $"{Textures.Count} textures in {PackageCount} packages");
    }

    public byte[] ReadHeaderBytes(TextureEntry t) => t.Package.ReadEntry(t.Index);

    /// <summary>Parse + cache the header for an entry.</summary>
    public TexHeader LoadHeader(TextureEntry t)
    {
        if (t.Header is { } h) return h;
        byte[] tag = ReadHeaderBytes(t);
        TexHeader hd = TigerTexture.ParseHeader(tag);
        t.Header = hd;
        return hd;
    }

    /// <summary>Resolve the pixel bytes for a texture: external buffer (@0x3C) or inline after the header.</summary>
    public byte[]? ReadPixels(TextureEntry t, out TexHeader header)
    {
        byte[] tag = ReadHeaderBytes(t);
        header = TigerTexture.ParseHeader(tag);
        t.Header = header;
        // Prefer the @0x3C "large texture" hash (high-res mips, streamed separately) when present;
        // otherwise the entry-table Reference points to the inline data buffer (e.g. most UI textures).
        if (header.HasExternalBuffer && _byHash.TryGetValue(header.BufferHash, out var loc))
        {
            try { return loc.pkg.ReadEntry(loc.idx); } catch { /* fall through */ }
        }
        if (t.Reference != 0 && t.Reference != 0xFFFFFFFF && _byHash.TryGetValue(t.Reference, out var loc2))
        {
            try { return loc2.pkg.ReadEntry(loc2.idx); } catch { return null; }
        }
        if (tag.Length > TigerTexture.HeaderSize) return tag.AsSpan(TigerTexture.HeaderSize).ToArray();
        return null;
    }

    /// <summary>Decode a texture's top mip to RGBA8. Returns (rgba, width, height) or null.</summary>
    public (byte[] rgba, int width, int height)? Decode(TextureEntry t)
    {
        byte[]? pixels = ReadPixels(t, out TexHeader h);
        if (pixels == null) return null;
        byte[]? rgba = TigerTexture.DecodeRgba(h, pixels);
        return rgba == null ? null : (rgba, h.Width, h.Height);
    }

    /// <summary>Decode a small mip (~target px) for a thumbnail. Returns (rgba, width, height) or null.</summary>
    public (byte[] rgba, int width, int height)? DecodeThumb(TextureEntry t, int target)
    {
        byte[]? pixels = ReadPixels(t, out TexHeader h);
        if (pixels == null) return null;
        byte[]? rgba = TigerTexture.DecodeThumb(h, pixels, target, out int w, out int hh);
        return rgba == null ? null : (rgba, w, hh);
    }

    /// <summary>Build a DDS for raw export. Returns null if pixels can't be resolved.</summary>
    public byte[]? BuildDds(TextureEntry t)
    {
        byte[]? pixels = ReadPixels(t, out TexHeader h);
        return pixels == null ? null : TigerTexture.BuildDds(h, pixels);
    }
}
