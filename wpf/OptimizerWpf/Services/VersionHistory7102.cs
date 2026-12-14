using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace OptimizerWpf.Services;

// Localized data, not language-specific literals in application code.
internal static class VersionHistory7102
{
    private static readonly IReadOnlyDictionary<string, string> Notes = Load();

    private static IReadOnlyDictionary<string, string> Load()
    {
        using var stream = typeof(VersionHistory7102).Assembly.GetManifestResourceStream("version-history-7102.json")
            ?? throw new InvalidDataException("Missing version history localization resource.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidDataException("Invalid version history localization resource.");
    }

    internal static string ForLanguage(string language) => Notes.TryGetValue(language, out var value) ? value : Notes["en"];
    internal static IEnumerable<string> Languages => Notes.Keys;
}
