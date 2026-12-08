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
                    Assert.Equal("{DynamicResource AccentBrush}", (string?)path.Attribute("Fill"));
                    Assert.Null(path.Attribute("Stroke"));
                    Assert.NotEmpty((string?)path.Attribute("Data") ?? "");
                }
            }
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
