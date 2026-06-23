using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using TextureCodex.App.ViewModels;
using Tiger;

namespace TextureCodex.App.Services;

/// <summary>Bounded background loader for grid thumbnails. Each tile loads once; decode runs off
/// the UI thread and the resulting bitmap is marshalled back (mirrors Audio Codex's preview pump).</summary>
public static class ThumbLoader
{
    private static readonly SemaphoreSlim Gate = new(6);

    public static void Request(TextureTile tile)
    {
        if (tile.LoadRequested) return;
        tile.LoadRequested = true;
        _ = LoadAsync(tile);
    }

    private static async Task LoadAsync(TextureTile tile)
    {
        await Gate.WaitAsync();
        try
        {
            var st = AppState.Instance;
            if (st.Manager == null) return;
            TextureEntry e = tile.Entry;

            string caption;
            byte[]? png;
            try
            {
                TexHeader h = st.Manager.LoadHeader(e);
                string kind = h.IsCubemap ? "  ◆cube" : h.Depth > 1 ? "  ◆vol" : "";
                caption = $"{h.Width}×{h.Height} · {h.FormatName}{kind}";
                png = st.GetThumbnailPng(e);
            }
            catch { png = null; caption = "—"; }

            if (png == null)
            {
                await Dispatcher.UIThread.InvokeAsync(() => { tile.Failed = true; tile.Caption = caption; });
                return;
            }
            // Create the Avalonia bitmap on the UI thread (bitmap construction off-thread is unreliable).
            string cap = caption;
            await Dispatcher.UIThread.InvokeAsync(() => { tile.Thumb = ImageUtil.LoadPng(png); tile.Caption = cap; });
        }
        catch { }
        finally { Gate.Release(); }
    }
}
