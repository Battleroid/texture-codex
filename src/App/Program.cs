using Avalonia;
using System;
using System.Collections.Generic;
using System.IO;

namespace TextureCodex.App;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--config")
        {
            var c = Services.AppState.Instance.Config;
            Console.WriteLine($"GameDir   = {c.GameDir}");
            Console.WriteLine($"ExportDir = {c.ExportDir}");
            Console.WriteLine($"Format    = {c.ExportFormat}");
            Console.WriteLine($"ExportDir(effective) = {Services.AppState.Instance.EffectiveExportDir}");
            return;
        }
        if (args.Length > 0 && args[0] == "--export-test")
        {
            var st = Services.AppState.Instance;
            var mgr = st.BuildIndex((p, m) => { });
            string dir = Path.Combine(Path.GetTempPath(), "texcodex_exporttest");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            // Pick a spread of supported textures across formats.
            var picks = new List<Tiger.TextureEntry>();
            var seen = new HashSet<ushort>();
            foreach (var t in mgr.Textures)
            {
                Tiger.TexHeader h;
                try { h = mgr.LoadHeader(t); } catch { continue; }
                if (!Tiger.TigerTexture.IsSupported(h.DxgiFormat)) continue;
                if (seen.Add(h.DxgiFormat)) picks.Add(t);
                if (picks.Count >= 8) break;
            }
            int ok = 0;
            foreach (var t in picks)
            {
                string? p = Services.TextureExporter.ExportOne(mgr, t, dir, alsoDds: true);
                Console.WriteLine($"  {(p != null ? "OK " : "FAIL")} {t.TagId} -> {p}");
                if (p != null) ok++;
            }
            Console.WriteLine($"Exported {ok}/{picks.Count} to {dir}");
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
