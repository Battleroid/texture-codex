using System.Buffers.Binary;
using Tiger;
using Probe;

// Texture Codex — Phase 0 discovery harness.
// Identify the texture FileType/FileSubType, confirm header offsets, decode samples.

string PKG_DIR = @"A:\Steam\steamapps\common\Marathon\packages";
string OODLE = @"A:\Steam\steamapps\common\Marathon\bin\x64\oo2core_9_win64.dll";
string OUT = Path.Combine(Path.GetTempPath(), "mara_texprobe");
Directory.CreateDirectory(OUT);

string cmd = args.Length > 0 ? args[0] : "hist";
Oodle.Initialize(OODLE);

// Load best package per pkg_id (largest entry table), mirroring PackageManager.Index.
Console.Error.WriteLine("Loading packages...");
string[] files = Directory.GetFiles(PKG_DIR, "*.pkg");
var best = new Dictionary<ushort, TigerPackage>();
var bestCount = new Dictionary<ushort, int>();
int loaded = 0;
foreach (string f in files)
{
    TigerPackage pkg;
    try { pkg = new TigerPackage(f); } catch { continue; }
    loaded++;
    if (!bestCount.TryGetValue(pkg.PkgId, out int c) || pkg.Entries.Count > c)
    {
        best[pkg.PkgId] = pkg;
        bestCount[pkg.PkgId] = pkg.Entries.Count;
    }
}
Console.Error.WriteLine($"Loaded {loaded} files -> {best.Count} unique packages.");

if (cmd == "hist")
{
    // (type,subtype) -> count, size stats, and per-package-name tallies.
    var count = new Dictionary<(byte, byte), long>();
    var sizeMin = new Dictionary<(byte, byte), uint>();
    var sizeMax = new Dictionary<(byte, byte), uint>();
    var sizeSum = new Dictionary<(byte, byte), double>();
    var pkgNames = new Dictionary<(byte, byte), Dictionary<string, int>>();

    foreach (var pkg in best.Values)
    {
        foreach (Entry e in pkg.Entries)
        {
            var k = (e.FileType, e.FileSubType);
            count[k] = count.GetValueOrDefault(k) + 1;
            sizeSum[k] = sizeSum.GetValueOrDefault(k) + e.FileSize;
            if (!sizeMin.TryGetValue(k, out uint mn) || e.FileSize < mn) sizeMin[k] = e.FileSize;
            if (!sizeMax.TryGetValue(k, out uint mx) || e.FileSize > mx) sizeMax[k] = e.FileSize;
            if (!pkgNames.TryGetValue(k, out var pn)) pkgNames[k] = pn = new();
            pn[pkg.Name] = pn.GetValueOrDefault(pkg.Name) + 1;
        }
    }

    Console.WriteLine($"\n{"type/sub",-10} {"count",10} {"avgSize",12} {"minSize",10} {"maxSize",12}   topPackages");
    Console.WriteLine(new string('-', 110));
    foreach (var k in count.Keys.OrderByDescending(k => count[k]))
    {
        double avg = sizeSum[k] / count[k];
        string top = string.Join(", ", pkgNames[k].OrderByDescending(p => p.Value).Take(3).Select(p => $"{p.Key}({p.Value})"));
        string tag = $"{k.Item1}/{k.Item2}";
        Console.WriteLine($"{tag,-10} {count[k],10} {avg,12:N0} {sizeMin[k],10:N0} {sizeMax[k],12:N0}   {top}");
    }
}
else if (cmd == "tex")
{
    // Known DXGI formats we care about for textures.
    var dxgi = KnownDxgi();
    // Candidate fixed-size header types to evaluate against the D2 "Beyond Light" offset layout.
    var candidates = new (byte t, byte s)[] { (32, 1), (32, 2), (32, 3), (32, 4), (32, 6), (32, 7), (33, 0), (33, 1), (33, 6), (34, 1), (34, 3), (24, 0) };

    foreach (var (t, s) in candidates)
    {
        var entries = new List<(TigerPackage pkg, Entry e)>();
        foreach (var pkg in best.Values)
            foreach (Entry e in pkg.Entries)
                if (e.FileType == t && e.FileSubType == s) entries.Add((pkg, e));
        if (entries.Count == 0) continue;

        int sample = Math.Min(400, entries.Count);
        int plausible = 0, knownFmt = 0, both = 0;
        var fmtHist = new Dictionary<ushort, int>();
        var samples = new List<string>();
        for (int i = 0; i < sample; i++)
        {
            var (pkg, e) = entries[i * entries.Count / sample];
            byte[] d;
            try { d = pkg.ReadEntry(e.Index); } catch { continue; }
            if (d.Length < 0x40) continue;
            ushort fmt = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x04));
            ushort w = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x22));
            ushort h = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x24));
            bool dimOk = w is >= 1 and <= 16384 && h is >= 1 and <= 16384;
            bool fmtOk = dxgi.ContainsKey(fmt);
            if (dimOk) plausible++;
            if (fmtOk) { knownFmt++; fmtHist[fmt] = fmtHist.GetValueOrDefault(fmt) + 1; }
            if (dimOk && fmtOk) both++;
            if (samples.Count < 4)
                samples.Add($"      idx={e.Index} sz={e.FileSize} fmt={fmt}({(fmtOk ? dxgi[fmt] : "?")}) w={w} h={h}  head={Convert.ToHexString(d.AsSpan(0, Math.Min(64, d.Length)))}");
        }
        Console.WriteLine($"\n=== {t}/{s}  ({entries.Count} entries, sampled {sample}) ===");
        Console.WriteLine($"  plausibleDims={plausible}/{sample}  knownFmt={knownFmt}/{sample}  BOTH={both}/{sample}");
        if (fmtHist.Count > 0)
            Console.WriteLine($"  formats: {string.Join(", ", fmtHist.OrderByDescending(p => p.Value).Take(8).Select(p => $"{dxgi[p.Key]}={p.Value}"))}");
        foreach (var ln in samples) Console.WriteLine(ln);
    }
}

else if (cmd == "mgr")
{
    // Validate the production TextureManager + TigerTexture layer end to end.
    var mgr = new TextureManager(PKG_DIR, OODLE);
    mgr.Index((p, m) => { if (p >= 1) Console.Error.WriteLine(m); });
    Console.WriteLine($"Indexed {mgr.Textures.Count} textures across {mgr.PackageCount} packages.");
    var cats = mgr.Textures.GroupBy(t => t.Category).OrderByDescending(g => g.Count()).Take(15);
    Console.WriteLine("Top categories: " + string.Join(", ", cats.Select(g => $"{g.Key}({g.Count()})")));

    int want = args.Length > 1 ? int.Parse(args[1]) : 12;
    int ok = 0;
    var seen = new HashSet<ushort>();
    foreach (var t in mgr.Textures)
    {
        if (ok >= want) break;
        TexHeader h;
        try { h = mgr.LoadHeader(t); } catch { continue; }
        if (!TigerTexture.IsSupported(h.DxgiFormat)) continue;
        if (seen.Contains(h.DxgiFormat) && ok > 6) continue;
        var dec = mgr.Decode(t);
        if (dec == null) continue;
        var (rgba, w, hh) = dec.Value;
        TexDecode.WritePng(Path.Combine(OUT, $"mgr_{t.TagId}_{h.FormatName}_{w}x{hh}.png"), rgba, w, hh);
        seen.Add(h.DxgiFormat); ok++;
        Console.WriteLine($"  OK {t.TagId} {h.FormatName,-16} {w}x{hh}  cat={t.Category} pkg={t.PackageName}");
    }
    Console.WriteLine($"\nDecoded {ok} via TextureManager -> {OUT}");
}
else if (cmd == "dump")
{
    // Dump full header bytes for a few working vs failing textures to compare buffer refs.
    var byHash = new Dictionary<uint, (TigerPackage pkg, int idx)>();
    foreach (var pkg in best.Values)
        for (int i = 0; i < pkg.Entries.Count; i++) byHash[pkg.TagHash(i)] = (pkg, i);

    string catFilter = args.Length > 1 ? args[1] : "ui_pvp";
    int shown = 0;
    foreach (var pkg in best.Values)
    {
        if (!TextureEntry.DeriveCategory(pkg.Name).Equals(catFilter, StringComparison.OrdinalIgnoreCase)) continue;
        foreach (Entry e in pkg.Entries)
        {
            if (!(e.FileType == 32 && e.FileSubType is 1 or 2 or 3)) continue;
            byte[] d;
            try { d = pkg.ReadEntry(e.Index); } catch { continue; }
            if (d.Length < 0x40) continue;
            ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x20));
            if (magic != 0xCAFE) continue;
            uint bufRef = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0x3C));
            bool resolves = bufRef != 0xFFFFFFFF && byHash.ContainsKey(bufRef);
            // entry.Reference (first u32 of entry row) — Tiger's tag->tag link.
            uint entRef = e.Reference;
            string entInfo = "no";
            if (byHash.TryGetValue(entRef, out var loc2))
                entInfo = $"{loc2.pkg.Name}#{loc2.idx} type={loc2.pkg.Entries[loc2.idx].FileType}/{loc2.pkg.Entries[loc2.idx].FileSubType} sz={loc2.pkg.Entries[loc2.idx].FileSize}";
            Console.WriteLine($"\n{pkg.TagHash(e.Index):X8} {pkg.Name} sub={e.FileSubType} len={d.Length} dataSz={BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0)):X8} bufRef={bufRef:X8} resolves={resolves}");
            Console.WriteLine($"  entry.Reference={entRef:X8} -> {entInfo}");
            Console.WriteLine("  " + Convert.ToHexString(d.AsSpan(0, 64)));
            if (++shown >= 6) return;
        }
    }
}
else if (cmd == "stats")
{
    var mgr = new TextureManager(PKG_DIR, OODLE);
    mgr.Index((p, m) => { });
    int total = mgr.Textures.Count, ok = 0, unsupported = 0, noPixels = 0, decErr = 0;
    var failByCat = new Dictionary<string, int>();
    var okByFmt = new Dictionary<string, int>();
    foreach (var t in mgr.Textures)
    {
        TexHeader h;
        try { h = mgr.LoadHeader(t); } catch { decErr++; continue; }
        if (!TigerTexture.IsSupported(h.DxgiFormat)) { unsupported++; Bump(failByCat, t.Category); continue; }
        byte[]? px;
        try { px = mgr.ReadPixels(t, out _); } catch { px = null; }
        if (px == null) { noPixels++; Bump(failByCat, t.Category); continue; }
        var rgba = TigerTexture.DecodeRgba(h, px);
        if (rgba == null) { decErr++; Bump(failByCat, t.Category); continue; }
        ok++; Bump(okByFmt, h.FormatName);
    }
    Console.WriteLine($"\nTotal {total}: OK={ok} ({100.0*ok/total:F1}%)  unsupportedFmt={unsupported}  noPixels={noPixels}  decErr={decErr}");
    Console.WriteLine("OK by format: " + string.Join(", ", okByFmt.OrderByDescending(k => k.Value).Select(k => $"{k.Key}={k.Value}")));
    Console.WriteLine("Failures by category: " + string.Join(", ", failByCat.OrderByDescending(k => k.Value).Take(12).Select(k => $"{k.Key}={k.Value}")));

    static void Bump(Dictionary<string, int> d, string k) => d[k] = d.GetValueOrDefault(k) + 1;
}
else if (cmd == "decode")
{
    var dxgi = KnownDxgi();
    // Cross-package tag-hash -> (pkg, index) map for resolving the large pixel buffer @0x3C.
    Console.Error.WriteLine("Building tag-hash map...");
    var byHash = new Dictionary<uint, (TigerPackage pkg, int idx)>();
    foreach (var pkg in best.Values)
        for (int i = 0; i < pkg.Entries.Count; i++)
            byHash[pkg.TagHash(i)] = (pkg, i);

    // Gather texture headers (32/1 main, 32/2 BC6H, 32/3 small).
    var headers = new List<(TigerPackage pkg, Entry e)>();
    foreach (var pkg in best.Values)
        foreach (Entry e in pkg.Entries)
            if (e.FileType == 32 && e.FileSubType is 1 or 2 or 3) headers.Add((pkg, e));
    Console.Error.WriteLine($"{headers.Count} texture headers found.");

    int want = args.Length > 1 ? int.Parse(args[1]) : 30;
    int dumped = 0, inline = 0, resolved = 0, failed = 0;
    var seenFmt = new HashSet<ushort>();
    // Spread the sample so we hit varied formats/packages.
    for (int n = 0; n < headers.Count && dumped < want; n++)
    {
        var (pkg, e) = headers[(int)((long)n * headers.Count / Math.Min(headers.Count, want * 40)) % headers.Count];
        byte[] hd;
        try { hd = pkg.ReadEntry(e.Index); } catch { continue; }
        if (hd.Length < 0x40) continue;
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(hd.AsSpan(0x20));
        if (magic != 0xCAFE) continue;
        ushort fmt = BinaryPrimitives.ReadUInt16LittleEndian(hd.AsSpan(0x04));
        ushort w = BinaryPrimitives.ReadUInt16LittleEndian(hd.AsSpan(0x22));
        ushort h = BinaryPrimitives.ReadUInt16LittleEndian(hd.AsSpan(0x24));
        uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(hd.AsSpan(0x00));
        uint bufRef = BinaryPrimitives.ReadUInt32LittleEndian(hd.AsSpan(0x3C));
        if (!dxgi.ContainsKey(fmt)) continue;

        // Prefer varied formats early.
        if (dumped > 8 && seenFmt.Contains(fmt) && (dumped % 3 != 0)) continue;

        byte[]? pixels = null;
        string src;
        if (bufRef != 0xFFFFFFFF && byHash.TryGetValue(bufRef, out var loc))
        {
            try { pixels = loc.pkg.ReadEntry(loc.idx); resolved++; src = $"buf {bufRef:X8} ({loc.pkg.Name}#{loc.idx})"; }
            catch { failed++; continue; }
        }
        else
        {
            // No external buffer: pixel data may follow the header inline.
            if (hd.Length > 0x40) { pixels = hd.AsSpan(0x40).ToArray(); inline++; src = "inline"; }
            else { failed++; continue; }
        }

        string tag = $"{pkg.TagHash(e.Index):X8}";
        string fmtName = dxgi[fmt];
        try
        {
            var rgba = TexDecode.DecodeTopMip(fmt, pixels!, w, h);
            if (rgba == null) { failed++; Console.WriteLine($"  SKIP {tag} {fmtName} {w}x{h} (no decoder)"); continue; }
            TexDecode.WritePng(Path.Combine(OUT, $"{tag}_{fmtName}_{w}x{h}.png"), rgba, w, h);
            // Also dump a .dds (header + full buffer) for external cross-check.
            File.WriteAllBytes(Path.Combine(OUT, $"{tag}_{fmtName}_{w}x{h}.dds"), TexDecode.BuildDds(fmt, w, h, pixels!));
            seenFmt.Add(fmt);
            dumped++;
            Console.WriteLine($"  OK   {tag} {fmtName,-16} {w,5}x{h,-5} dataSz={dataSize,-9} bufSz={pixels!.Length,-9} src={src}");
        }
        catch (Exception ex) { failed++; Console.WriteLine($"  ERR  {tag} {fmtName} {w}x{h}: {ex.Message}"); }
    }
    Console.WriteLine($"\nDumped {dumped} PNGs to {OUT}  (resolved={resolved} inline={inline} failed={failed})");
}

static Dictionary<ushort, string> KnownDxgi() => new()
{
    [28] = "R8G8B8A8_UNORM", [29] = "R8G8B8A8_SRGB", [87] = "B8G8R8A8_UNORM", [88] = "B8G8R8A8_SRGB",
    [10] = "R16G16B16A16_FLOAT", [2] = "R32G32B32A32_FLOAT", [61] = "R8_UNORM", [49] = "R8G8_UNORM",
    [71] = "BC1_UNORM", [72] = "BC1_SRGB", [74] = "BC2_UNORM", [75] = "BC2_SRGB",
    [77] = "BC3_UNORM", [78] = "BC3_SRGB", [80] = "BC4_UNORM", [81] = "BC4_SNORM",
    [83] = "BC5_UNORM", [84] = "BC5_SNORM", [95] = "BC6H_UF16", [96] = "BC6H_SF16",
    [98] = "BC7_UNORM", [99] = "BC7_SRGB",
};
