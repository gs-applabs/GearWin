using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// Community-discovered metadata from the approved roadmap. These are deliberately
// NOT active feature rows or build compatibility claims.
public sealed record ViveCandidate(string Title, string[] Ids, string Reference, string Source)
{
    public string IdText => string.Join(", ", Ids);
    public string Evidence => Reference + " | " + Source;
}

internal static class ViveCandidateCatalog
{
    internal const string Observed = "2026-12-09";
    private const string Community = "https://pureinfotech.com/vivetool-codes-enable-features-windows-11/";
    internal static IReadOnlyList<ViveCandidate> All { get; } = new ViveCandidate[]
    {
        new("Start resize and customization", new[] { "61754985", "61225604", "61596616", "61596617", "61596618", "61596619" }, "26300.8553", "https://allthings.how/how-to-enable-the-resizable-start-menu-on-windows-11-insider/"),
        new("New Search settings", new[] { "62762248" }, "KB5124008", Community),
        new("Temporary files Settings UI", new[] { "61456288" }, "26340.9354", Community),
        new("File Explorer middle-click", new[] { "61465695", "61465915" }, "26300.8687", Community),
        new("Task Manager create-task dark mode", new[] { "62261462" }, "26300.8687", Community),
        new("File-size display option (disable new formatting)", new[] { "61014711" }, "26300.8346", Community),
        new("Windows Update available-updates section", new[] { "60897831" }, "26300.8289", Community),
        new("Modern Run dialog", new[] { "57156807" }, "26300.8289", Community),
        new("Quick Settings network speed test", new[] { "62148964" }, "26340.9767", Community),
        new("Quick Settings mobile devices", new[] { "62103454" }, "26340.9577 / 26340.9767", Community),
        new("Explorer list-style previews", new[] { "62932453" }, "26340.9577", Community),
        new("New AutoPlay dialog", new[] { "62141177" }, "26340.9212", Community),
        new("New Device Info card", new[] { "62369220" }, "26340.9354", Community),
        new("Magnifier shortcut setting", new[] { "63919219" }, "26340.9767", Community),
        new("Windows Update tray context menu", new[] { "63470925" }, "26340.9882", Community),
        new("New Gaming Task View", new[] { "60761441" }, "26340.9750", Community),
        new("Battery widget", new[] { "62902988", "63641093" }, "26340.9750", Community),
        new("Explorer profile-folder shortcut", new[] { "61815311" }, "26340.9616", Community),
        new("Reading Assist", new[] { "64866303" }, "26340.10013", Community),
        new("Context menu dependency extension", new[] { "61934903" }, "60813048 / 49453572; build varies", "https://www.neowin.net/guides/how-to-enable-the-new-context-menu-in-windows-11-with-vivetool/"),
    };

    internal static bool IsUncertified(string id) => All.Any(item => item.Ids.Contains(id));
}
