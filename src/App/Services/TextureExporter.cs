using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Tiger;

namespace TextureCodex.App.Services;

/// <summary>Exports textures to PNG (always) and optionally DDS, single or in bulk.</summary>
public static class TextureExporter
{
    /// <summary>Export one texture. Returns the PNG path, or null on failure.</summary>
    public static string? ExportOne(TextureManager mgr, TextureEntry t, string dir, bool alsoDds)
    {
        Directory.CreateDirectory(dir);
        byte[]? pixels = mgr.ReadPixels(t, out TexHeader h);
        if (pixels == null) return null;
        byte[]? rgba = TigerTexture.DecodeRgba(h, pixels);
        if (rgba == null) return null;

        string baseName = $"{t.TagId}_{h.FormatName}_{h.Width}x{h.Height}";
        string pngPath = Path.Combine(dir, baseName + ".png");
        // ImageSharp encode (managed, thread-safe) so bulk export can run fully parallel.
        using (var img = Image.LoadPixelData<Rgba32>(rgba, h.Width, h.Height))
            img.SaveAsPng(pngPath);

        if (alsoDds)
        {
            try { File.WriteAllBytes(Path.Combine(dir, baseName + ".dds"), TigerTexture.BuildDds(h, pixels)); }
            catch { }
        }
        return pngPath;
    }

    /// <summary>Export many textures in parallel with progress + cancellation. Returns count written.</summary>
    public static async Task<int> ExportBulk(
        TextureManager mgr, IReadOnlyList<TextureEntry> items, string dir, bool alsoDds, bool byCategory,
        Action<double, string> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(dir);
        int total = items.Count, done = 0, ok = 0;
        var opts = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2), CancellationToken = ct };
        try
        {
            await Parallel.ForEachAsync(items, opts, (t, token) =>
            {
                string target = byCategory ? Path.Combine(dir, Sanitize(t.Category)) : dir;
                try { if (ExportOne(mgr, t, target, alsoDds) != null) Interlocked.Increment(ref ok); }
                catch { }
                int d = Interlocked.Increment(ref done);
                if (d % 16 == 0 || d == total)
                    progress(d / (double)total, $"Exporting {d}/{total} • {Volatile.Read(ref ok)} written");
                return ValueTask.CompletedTask;
            });
        }
        catch (OperationCanceledException) { }
        progress(1, $"Exported {ok} textures to {dir}");
        return ok;
    }

    static string Sanitize(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }
}
