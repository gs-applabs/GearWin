using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests
{
    public class IconDesignTests
    {
        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return dir!.FullName;
        }

        [Fact]
        public void EverySharedGlyphHasFilledThemeAwareGeometryAndNoDecorativeStroke()
        {
            var root = Root();
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            var doc = XDocument.Load(Path.Combine(root, "wpf", "OptimizerWpf", "Views", "HeaderGlyphIcon.xaml"));
            var parts = doc.Descendants(p + "Canvas").ToArray();
            Assert.Equal(Enum.GetValues<GlyphKind>().Length, parts.Length);
            foreach (var kind in Enum.GetValues<GlyphKind>())
            {
                var part = Assert.Single(parts.Where(e => (string?)e.Attribute(x + "Name") == "Part" + kind));
                Assert.NotEmpty(part.Elements(p + "Path"));
                foreach (var path in part.Elements(p + "Path"))
                {
                    Assert.Equal("{DynamicResource GearWinHeaderGlyphBrush}", (string?)path.Attribute("Fill"));
                    Assert.Null(path.Attribute("Stroke"));
                    Assert.NotEmpty((string?)path.Attribute("Data") ?? "");
                }
            }
        }

        [Fact]
        public void AppIconUsesNative32BitDibFramesAndDecodesInWpf()
        {
            var path = Path.Combine(Root(), "wpf", "OptimizerWpf", "AppIcon.ico");
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(7, System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4, 2)));
            for (var i = 0; i < 7; i++)
            {
                var off = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(6 + i * 16 + 12, 4));
                Assert.Equal(40, System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(off, 4)));
                Assert.Equal(32, System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(off + 14, 2)));
            }
            using var stream = File.OpenRead(path);
            var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Assert.Equal(7, decoder.Frames.Count);
            Assert.Contains(decoder.Frames, f => f.PixelWidth == 256 && f.PixelHeight == 256);
        }

        [Fact]
        public void SixHardwareIllustrationsUseIndexedAlphaPngWithoutBakedBackground()
        {
            var assets = Path.Combine(Root(), "wpf", "OptimizerWpf", "Assets");
            foreach (var kind in new[] { "cpu", "ram", "gpu", "disk", "ssd", "nvme" })
            {
                var bytes = File.ReadAllBytes(Path.Combine(assets, kind + "-icon.png"));
                Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes.Take(8).ToArray());
                Assert.Equal(320, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
                Assert.Equal(208, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));
                Assert.Contains("tRNS", System.Text.Encoding.ASCII.GetString(bytes));
            }
        }
    }
}
