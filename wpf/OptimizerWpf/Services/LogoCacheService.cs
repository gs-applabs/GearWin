using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OptimizerWpf.Services
{
    // Product-specific, build-time assets only. Old favicon cache is deliberately ignored:
    // neither publisher favicons nor user-writable files are authoritative product identities.
    public static class LogoCacheService
    {
        internal sealed record IconSource(string Id, string Name, string Url, string? Sha256);

        private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Chrome"] = "Google.Chrome",
            ["Edge"] = "Microsoft.Edge",
            ["Brave"] = "BraveSoftware.BraveBrowser",
            ["Opera"] = "Opera.Opera",
            ["Firefox"] = "Mozilla.Firefox",
            ["OperaGX"] = "Opera.OperaGX",
            ["Vivaldi"] = "VivaldiTechnologies.Vivaldi"
        };

        private static readonly Lazy<Dictionary<string, IconSource>> Catalog = new(() =>
        {
            using var stream = typeof(LogoCacheService).Assembly.GetManifestResourceStream("recommended-icons.json");
            if (stream == null) return new(StringComparer.OrdinalIgnoreCase);
            var items = JsonSerializer.Deserialize<IconSource[]>(stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? Array.Empty<IconSource>();
            return items.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);
        });

        private sealed record ImageEntry(Task<ImageSource?> Task, long LastAccess);
        private static readonly object CacheGate = new();
        private static readonly Dictionary<string, ImageEntry> Images = new(StringComparer.OrdinalIgnoreCase);
        private static readonly SemaphoreSlim DecodeGate = new(2, 2);
        private static long _access;

        internal static IconSource? SourceFor(string key)
        {
            if (Aliases.TryGetValue(key, out var id)) key = id;
            return Catalog.Value.TryGetValue(key, out var source) ? source : null;
        }

        public static bool HasLogoSource(string key) => SourceFor(key) != null;

        public static Task<ImageSource?> GetLogoAsync(string key)
        {
            var source = SourceFor(key);
            if (source == null) return Task.FromResult<ImageSource?>(null);
            lock (CacheGate)
            {
                if (Images.TryGetValue(source.Id, out var existing))
                {
                    Images[source.Id] = existing with { LastAccess = ++_access };
                    TrimCompletedImages(source.Id);
                    return existing.Task;
                }
                var task = Task.Run(() => DecodeBoundedAsync(source.Id));
                Images[source.Id] = new ImageEntry(task, ++_access);
                _ = task.ContinueWith(_ =>
                {
                    lock (CacheGate) TrimCompletedImages(null);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                TrimCompletedImages(source.Id);
                return task;
            }
        }

        private static async Task<ImageSource?> DecodeBoundedAsync(string id)
        {
            await DecodeGate.WaitAsync().ConfigureAwait(false);
            try { return Decode(id); }
            finally { DecodeGate.Release(); }
        }

        static LogoCacheService() => PerformanceProfileService.Changed += OnProfileChanged;

        private static void OnProfileChanged()
        {
            lock (CacheGate) TrimCompletedImages(null);
        }

        internal static int CacheBudget(PerformanceTier tier) => tier switch
        {
            PerformanceTier.Low => 4,
            PerformanceTier.Balanced => 24,
            _ => int.MaxValue
        };

        // Preserve in-flight single-flight tasks and frozen images held by
        // controls. The cache owns only completed image references.
        internal static string[] SelectEvictions(IEnumerable<(string Id, long LastAccess, bool Completed)> entries,
            int budget, string? keep)
        {
            var completed = entries.Where(x => x.Completed).ToArray();
            return completed.Where(x => !string.Equals(x.Id, keep, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.LastAccess).ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                .Take(Math.Max(0, completed.Length - budget)).Select(x => x.Id).ToArray();
        }

        private static void TrimCompletedImages(string? keep)
        {
            foreach (var id in SelectEvictions(Images.Select(pair =>
                (pair.Key, pair.Value.LastAccess, pair.Value.Task.IsCompleted)),
                CacheBudget(PerformanceProfileService.Current.Tier), keep))
                Images.Remove(id);
        }

        internal const int MaxLogoPixels = 192;
        internal static (int Width, int Height) DecodeDimensions(int width, int height)
        {
            if (width <= 0 || height <= 0 || width > 4096 || height > 4096 || (long)width * height > 8_000_000)
                return (0, 0);
            double scale = Math.Min(1d, MaxLogoPixels / (double)Math.Max(width, height));
            return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        }

        private static ImageSource? Decode(string id)
        {
            try
            {
                using var stream = typeof(LogoCacheService).Assembly.GetManifestResourceStream(
                    "recommended-icon." + id.ToLowerInvariant() + ".png");
                if (stream == null) return null; // development build without prepared assets
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
                if (decoder is not PngBitmapDecoder || decoder.Frames.Count != 1) return null;
                var frame = decoder.Frames[0];
                var dimensions = DecodeDimensions(frame.PixelWidth, frame.PixelHeight);
                if (dimensions.Width < 16 || dimensions.Height < 16) return null;
                stream.Position = 0;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = stream;
                // Preserve genuine detail; don't synthesize pixels in a small source.
                if (frame.PixelWidth >= frame.PixelHeight) bmp.DecodePixelWidth = dimensions.Width;
                else bmp.DecodePixelHeight = dimensions.Height;
                bmp.EndInit();
                if (bmp.PixelWidth < 16 || bmp.PixelHeight < 16) return null;
                bmp.Freeze();
                return bmp;
            }
            catch { return null; } // neutral fallback, never substitute another product
        }
    }
}
