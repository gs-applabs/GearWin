using System;
using System.Globalization;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class CatalogRowParsingTests
    {
        [Theory]
        [InlineData("el-GR")]
        [InlineData("de-DE")]
        [InlineData("en-US")]
        public void UsCatalogDatesAreReadInEveryRegion(string culture)
        {
            const string html = "<tr id=\"11111111-2222-3333-4444-555555555555_row\"><td class=\"tableRow\">" +
                "<a href=\"#\">Contoso - Net &amp; Wireless - 2.0.0.0</a></td><td>Drivers (Networking)</td>" +
                "<td>2.0.0.0</td><td>3/15/2024</td></tr>";
            var rows = WithCulture(culture, () => DriverService.ParseCatalogRows(
                new PnpDeviceInfo("Adapter", @"PCI\VEN_1234&DEV_5678", new Version(1, 0, 0, 0), DateTime.MinValue)
                { DeviceInstanceId = @"PCI\VEN_1234&DEV_5678\1" }, html));
            var row = Assert.Single(rows);
            Assert.Equal(new DateTime(2024, 3, 15), row.ReleaseDate);
            Assert.Equal("Contoso - Net & Wireless - 2.0.0.0", row.Title);
        }

        private static T WithCulture<T>(string name, Func<T> action)
        {
            var previous = CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture = new CultureInfo(name); return action(); }
            finally { CultureInfo.CurrentCulture = previous; }
        }
    }
}
