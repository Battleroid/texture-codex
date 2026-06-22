using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace TextureCodex.App.Services;

/// <summary>RGBA8 <-> Avalonia bitmap helpers. Bitmap construction/encode is thread-safe
/// (memory + Skia), so these run on background decode threads; only assignment to controls
/// must marshal to the UI thread.</summary>
public static class ImageUtil
{
    /// <summary>Build a WriteableBitmap from straight (unpremultiplied) RGBA8 pixels.</summary>
    public static WriteableBitmap FromRgba(byte[] rgba, int w, int h)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96),
            PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var fb = bmp.Lock();
        int rowBytes = w * 4;
        if (fb.RowBytes == rowBytes)
        {
            Marshal.Copy(rgba, 0, fb.Address, Math.Min(rgba.Length, rowBytes * h));
        }
        else
        {
            // Framebuffer stride differs from packed rows — copy row by row.
            for (int y = 0; y < h; y++)
                Marshal.Copy(rgba, y * rowBytes, fb.Address + y * fb.RowBytes, rowBytes);
        }
        return bmp;
    }

    public static Bitmap LoadPng(byte[] png)
    {
        using var ms = new MemoryStream(png);
        return new Bitmap(ms);
    }

    /// <summary>Encode RGBA into a PNG, downscaled so the longest side is at most <paramref name="maxSide"/>.
    /// Uses ImageSharp (managed, thread-safe) so it runs safely on concurrent decode threads.</summary>
    public static byte[] EncodeThumbPng(byte[] rgba, int w, int h, int maxSide)
    {
        using var img = Image.LoadPixelData<Rgba32>(rgba, w, h);
        int longest = Math.Max(w, h);
        if (longest > maxSide)
        {
            double scale = (double)maxSide / longest;
            int tw = Math.Max(1, (int)Math.Round(w * scale)), th = Math.Max(1, (int)Math.Round(h * scale));
            img.Mutate(x => x.Resize(tw, th));
        }
        using var ms = new MemoryStream();
        img.SaveAsPng(ms);
        return ms.ToArray();
    }
}
