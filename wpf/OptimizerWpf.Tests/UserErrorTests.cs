using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class UserErrorTests
{
    [Fact]
    public void EnglishDetailFollowsASentenceInTheUserLanguage()
    {
        static string Show(Exception ex, string language) => UserError.Text(ex, language, key => "<" + key + ">", text => text == "from catalog");
        Assert.Equal("<Err_Access> (denied)", Show(new UnauthorizedAccessException("denied"), "el"));
        Assert.Equal("<Err_Missing> (gone)", Show(new FileNotFoundException("gone"), "de"));
        Assert.Equal("<Err_Data> (bad)", Show(new AggregateException(new InvalidDataException("bad")), "el"));
        Assert.Equal("<Err_Other> (odd)", Show(new InvalidOperationException("odd"), "el"));
        Assert.Equal("denied", Show(new UnauthorizedAccessException("denied"), "en"));
        Assert.Equal("from catalog", Show(new IOException("from catalog"), "el"));
        Assert.Equal("windows text", Show(new System.ComponentModel.Win32Exception(5, "windows text"), "el"));
        Assert.All(UserError.Keys, key => Assert.NotEqual(key, LanguageService.T(key)));
    }

    [Fact]
    public void RetainedErrorPartsRenderInCurrentLanguageWithoutChangingTechnicalDetail()
    {
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("el");
            var parts = UserError.StatusParts(new AggregateException(new UnauthorizedAccessException("fixture-denied-4731")));
            var scan = new ScanState();
            scan.SetStatusParts(parts);
            var state = new StatusService.State();
            using (var scope = state.BeginScope("fixture")) scope.EndParts(parts);
            foreach (var language in new[] { "en", "fr", "el" })
            {
                LanguageService.SetLanguage(language);
                var expected = LanguageService.T("Err_Access") + " (fixture-denied-4731)";
                Assert.Equal(expected, scan.Status);
                Assert.Equal(expected, state.Capture().Completion);
            }
            Assert.Equal("native-detail", StatusService.RenderParts(UserError.StatusParts(new System.ComponentModel.Win32Exception(5, "native-detail"))));
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void ViewsDoNotPutRawExceptionTextOnScreen()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "OptimizerWpf", "Views"))) root = root.Parent;
        Assert.NotNull(root);
        var offenders = Directory.GetFiles(Path.Combine(root!.FullName, "OptimizerWpf", "Views"), "*.cs")
            .SelectMany(file => File.ReadLines(file).Where(line => Regex.IsMatch(line, @"(?<![\w.])ex\.Message\b") &&
                !line.Contains("Trace.")).Select(line => Path.GetFileName(file) + ": " + line.Trim()));
        Assert.Empty(offenders);
    }
}
