using System;
using System.IO;
using System.Linq;
using System.Resources;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OptimizerWpf;
using OptimizerWpf.Views;
using Xunit;

namespace OptimizerWpf.Tests;

// Native embedded-resource and alpha-compositing gate. No HomeView instance,
// hardware queries, settings changes, inventory or background subscriptions.
public class HomeTileArtworkTests
{
    [Fact]
    public void EmbeddedArtworkRendersAcrossAllPaletteBackgrounds()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { Audit(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static void Audit()
    {
        string[] names = { "cpu", "gpu", "ram", "disk", "ssd", "nvme" };
        var assembly = typeof(HomeView).Assembly;
        var resources = new ResourceManager(assembly.GetName().Name + ".g", assembly);
        var images = new BitmapSource[names.Length];
        var hashes = new System.Collections.Generic.HashSet<string>();
        long totalBytes = 0;
        for (int i = 0; i < names.Length; i++)
        {
            using var stream = resources.GetStream("assets/" + names[i] + "-icon.png",
                System.Globalization.CultureInfo.InvariantCulture);
            Assert.NotNull(stream);
            totalBytes += stream!.Length;
            Assert.True(hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))));
            stream.Position = 0;
            var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = Assert.Single(decoder.Frames);
            Assert.Equal(320, frame.PixelWidth);
            Assert.Equal(208, frame.PixelHeight);
            var image = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            image.Freeze();
            var pixels = new byte[320 * 208 * 4];
            image.CopyPixels(pixels, 320 * 4, 0);
            foreach (int corner in new[] { 0, 319, 207 * 320, 208 * 320 - 1 })
                Assert.Equal((byte)0, pixels[corner * 4 + 3]);
            int visible = 0, clear = 0;
            for (int p = 3; p < pixels.Length; p += 4)
            {
                if (pixels[p] >= 128) visible++;
                if (pixels[p] == 0) clear++;
            }
            Assert.True(visible > 320 * 208 / 10, names[i] + " lacks visible artwork");
            Assert.True(clear > 320 * 208 / 10, names[i] + " lacks transparent surround");
            images[i] = image;
        }
        Assert.Equal(6, hashes.Count);
        Assert.True(totalBytes <= 100000, "Home PNG assets exceed compact file budget");
        var output = Environment.GetEnvironmentVariable("GEARWIN_HOME_ARTWORK_AUDIT");
        if (!string.IsNullOrWhiteSpace(output)) Directory.CreateDirectory(output);
        int palettes = 0, captures = 0;
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        foreach (bool dark in new[] { false, true })
        {
            var bg = pair.Get(dark).CardBg;
            var label = $"{palettes:D2}-{(dark ? "dark" : "light")}";
            Render(images, bg, 96, output, label);
            captures++;
            if (palettes < 2)
                foreach (double dpi in new[] { 144.0, 192.0 })
                {
                    Render(images, bg, dpi, output, label);
                    captures++;
                }
            palettes++;
        }
        Assert.Equal(ThemeCatalog.AllIncludingSkins.Count * 2, palettes);
        Console.WriteLine($"HOME artwork: {images.Length} embedded PNGs, {totalBytes} bytes, {palettes} palettes, {captures} native raster sheets");
    }

    private static void Render(BitmapSource[] images, Color bg, double dpi, string? output, string label)
    {
        const int width = 600, height = 260;
        // Render on the opaque card color; the real card supplies its own surface.
        bg.A = 255;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, width, height));
            for (int i = 0; i < images.Length; i++)
                dc.DrawImage(images[i], new Rect((i % 3) * 200, (i / 3) * 130, 200, 130));
        }
        double scale = dpi / 96;
        int w = (int)(width * scale), h = (int)(height * scale);
        var raster = new RenderTargetBitmap(w, h, dpi, dpi, PixelFormats.Pbgra32);
        raster.Render(v);
        var pixels = new byte[w * h * 4];
        raster.CopyPixels(pixels, w * 4, 0);
        for (int i = 0; i < images.Length; i++)
        {
            int x = (int)((i % 3) * 200 * scale), y = (int)((i / 3) * 130 * scale);
            int right = x + (int)(200 * scale), bottom = y + (int)(130 * scale);
            int changed = 0;
            for (int row = y; row < bottom; row++)
            for (int col = x; col < right; col++)
            {
                int p = (row * w + col) * 4;
                if (Math.Abs(pixels[p] - bg.B) + Math.Abs(pixels[p+1] - bg.G) + Math.Abs(pixels[p+2] - bg.R) > 24)
                    changed++;
            }
            Assert.True(changed > (right - x) * (bottom - y) / 20, $"Invisible tile {i} on {label}/{dpi}");
            int corner = (y * w + x) * 4;
            Assert.InRange(Math.Abs(pixels[corner] - bg.B), 0, 2);
            Assert.InRange(Math.Abs(pixels[corner+1] - bg.G), 0, 2);
            Assert.InRange(Math.Abs(pixels[corner+2] - bg.R), 0, 2);
        }
        if (!string.IsNullOrWhiteSpace(output))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(raster));
            using var stream = File.Create(Path.Combine(output, $"home-{label}-{dpi:F0}.png"));
            encoder.Save(stream);
        }
    }
}
