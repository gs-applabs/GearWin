using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

// The migration core also runs on Linux from the command line and reports in English. On screen,
// its known sentences are shown in the selected language; anything else, such as the message of
// an exception, follows unchanged as the technical detail.
internal static class MigrationMessage
{
    internal static readonly (string Key, string English)[] Sentences =
    {
        ("Mig_SelectFolders", "Select source and destination folders."),
        ("Mig_AbsolutePaths", "Select absolute folder paths."),
        ("Mig_MustExist", "The selected folders must exist."),
        ("Mig_Overlap", "Source and destination must not overlap."),
        ("Mig_LinkedRoots", "Linked folder roots or ancestors are not permitted."),
        ("Mig_ChangedScan", "Folder changed or redirected during scan."),
        ("Mig_ScanLimit", "Scan limit reached. Inspect the folder manually."),
        ("Mig_Names", "Source names are not portable or collide on a case-insensitive destination."),
        ("Mig_Special", "Special or unsupported filesystem entry; scan cannot verify it."),
        ("Mig_FileLimits", "File exceeds destination limits or requires manual encrypted/offline transfer."),
        ("Mig_DestChanged", "Destination folder changed or redirected during scan."),
        ("Mig_FsChanged", "Destination filesystem changed during scan."),
        ("Mig_NoSpace", "Insufficient available destination space."),
        ("Mig_LinksSkipped", "Linked files/directories were skipped. Review before copying."),
        ("Mig_CheckedOnly", "Metadata and free space checked only. No files were copied or written. Destination write permission, source file readability and post-copy integrity have not been verified."),
        ("Mig_CopyPlatform", "File copy requires Windows or Linux x64 with statx."),
        ("Mig_CancelOutput", "Canceled; any output folder is incomplete."),
        ("Mig_Copied", "File contents copied and verified."),
        ("Mig_Times", "Timestamps preserved."),
        ("Mig_TimesExcept", "Timestamps preserved except for {0} entries."),
        ("Mig_NotMigrated", "Permissions, ownership, alternate streams, application settings and boot state are not migrated."),
        ("Mig_Streams", "{0} files have alternate data streams that were not copied."),
        ("Mig_BundleDone", "Selected folders copied and verified. Review manually before importing settings on another computer."),
        ("Mig_CancelBundle", "Canceled; any staging bundle is incomplete."),
        ("Mig_Staged", "Verified profile staged in a new folder. No live application settings were changed."),
        ("Mig_CancelStaging", "Canceled; any staging folder is incomplete."),
        ("Mig_ManifestMatch", "Profile contents match the manifest. The manifest is not an authenticated signature."),
        ("Mig_CancelVerify", "Verification canceled."),
        ("Mig_PreviewNew", "Preview only; no settings written. Import requires a closed editor, existing ordinary User directory and absent settings.json."),
        ("Mig_PreviewMerge", "Preview only; no settings written. The existing settings.json would be merged and backed up; its comments are not kept."),
        ("Mig_Imported", "Supported editor preferences imported into a previously absent settings file."),
        ("Mig_Merged", "Supported editor preferences merged; the previous settings file was backed up."),
        ("Mig_CancelImport", "Import canceled; any staging file is incomplete."),
        ("Mig_Recovered", "Archive contents recovered and verified into a new folder. No live application settings were changed."),
        ("Mig_FailCheck", "Check was incomplete:"),
        ("Mig_FailCopy", "Incomplete copy:"),
        ("Mig_FailBundle", "Bundle incomplete:"),
        ("Mig_FailStaging", "Profile staging incomplete:"),
        ("Mig_FailVerify", "Profile verification incomplete:"),
        ("Mig_FailImport", "Import incomplete:"),
        ("Mig_FailRecovery", "Recovery incomplete:"),
        ("Mig_FailPreflight", "Folder preflight failed:"),
    };

    private static readonly (string Key, Regex Pattern)[] Patterns = Sentences
        .OrderByDescending(s => s.English.Length)
        .Select(s => (s.Key, new Regex(@"\A" + Regex.Escape(s.English).Replace(@"\{0}", "([0-9]+)") + @"(?= |\z)",
            RegexOptions.CultureInvariant)))
        .ToArray();

    // Retain catalog keys and literal technical detail, not the current
    // rendered language or a delegate capturing the originating view.
    internal static StatusService.Part[] StatusParts(string message)
    {
        var parts = new List<StatusService.Part>();
        var rest = message ?? "";
        while (rest.Length > 0 && parts.Count < 120)
        {
            var found = Patterns.Select(p => (p.Key, Match: p.Pattern.Match(rest))).FirstOrDefault(p => p.Match.Success);
            if (found.Key == null) break;
            if (parts.Count > 0) parts.Add(StatusService.Part.Literal(" "));
            parts.Add(found.Match.Groups.Count > 1
                ? StatusService.Part.Format(found.Key, found.Match.Groups[1].Value)
                : StatusService.Part.Key(found.Key));
            rest = rest[found.Match.Length..].TrimStart();
        }
        if (rest.Length > 0)
        {
            if (parts.Count > 0) parts.Add(StatusService.Part.Literal(" "));
            parts.Add(StatusService.Part.Literal(rest));
        }
        return StatusService.CopyParts(parts);
    }

    internal static string Text(string message) => Text(message, LanguageService.Current, LanguageService.T);

    internal static string Text(string message, string language, Func<string, string> translate)
    {
        if (language == "en" || string.IsNullOrEmpty(message)) return message;
        var parts = new List<string>();
        var rest = message;
        while (rest.Length > 0)
        {
            var found = Patterns.Select(p => (p.Key, Match: p.Pattern.Match(rest))).FirstOrDefault(p => p.Match.Success);
            if (found.Key == null) break;
            var text = translate(found.Key);
            if (found.Match.Groups.Count > 1) text = text.Replace("{0}", found.Match.Groups[1].Value);
            parts.Add(text);
            rest = rest[found.Match.Length..].TrimStart();
        }
        if (rest.Length > 0) parts.Add(rest);
        return string.Join(" ", parts);
    }
}
