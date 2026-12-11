using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf
{
    // Πώς πλοηγείται ο χρήστης σε ένα skin: κανονική λωρίδα καρτελών, στενή κάθετη μπάρα εικονιδίων,
    // πλατιά κάθετη μπάρα εικονιδίου+κειμένου (τύπου PC Manager / Ρυθμίσεις των Windows 11), ή μόνο κλασικό μενού.
    public enum SkinNav { Tabs, CompactRail, WideRail, MenuOnly }

    // 6.1.0 - ΕΝΑ σημείο ορισμού κάθε skin (πριν ήταν διάσπαρτα "if DisplayName == ..." σε 4 αρχεία).
    // Skin = παλέτα θέματος (ThemeCatalog) + διάταξη (Nav, μενού) + σχήμα (γωνίες/περίγραμμα κουμπιών).
    // FlatBackground: χωρίς κινούμενο/στατικό φόντο (τα πραγματικά Mica-στυλ UI δεν έχουν τέτοιο).
    // HeroHome: η Αρχική εμφανίζεται ως PC Manager "hero" (Ενίσχυση + Έλεγχος υγείας) αντί για την κανονική.
    public record SkinInfo(string ThemeName, SkinNav Nav, bool ShowMenuBar, double CornerRadius, double ButtonBorder,
        bool FlatBackground, bool HeroHome);

    public sealed record SkinQuickAction(string Route, string TitleKey, string? DetailKey = null);

    public static class SkinCatalog
    {
        // Presentation only. All destinations pass through the existing canonical
        // navigation resolver; no alternate scanning or mutation implementation.
        internal static IReadOnlyList<SkinQuickAction> QuickActions(string? themeName) => themeName switch
        {
            "Microsoft PC Manager" => new SkinQuickAction[]
            {
                new("Health#2", "Sub_Cleanup", "PcmHome_StorageDesc"),
                new("Health#1", "Sub_Performance", "PcmHome_ProcessesDesc"),
                new("Health#3", "Sub_Startup", "PcmHome_StartupDesc"),
                new("Bloatware#0", "PcmHome_UpdatesTitle", "PcmHome_UpdatesDesc"),
                new("Network#0", "Sub_Security"),
                new("Health#0", "Sub_Repair")
            },
            "Windows Classic" => new SkinQuickAction[]
            {
                new("System#1", "Sub_Tools"), new("System#0", "Sub_Info"),
                new("Tweaks#0", "TabTweaks"), new("Health#3", "Sub_Startup"),
                new("Health#0", "Sub_Repair"), new("Network#0", "Sub_Security")
            },
            "Windows 11 Settings" => new SkinQuickAction[]
            {
                new("System#0", "Sub_Info"), new("Network#1", "Sub_Network"),
                new("Bloatware#1", "Sub_Apps"), new("Bloatware#0", "Sub_Updates"),
                new("Network#0", "Sub_Security"), new("Health#3", "Sub_Startup")
            },
            "Gaming Hub" => new SkinQuickAction[]
            {
                new("GamesMedia#0", "Sub_Games"), new("Health#1", "Sub_Performance"),
                new("System#0", "Sub_Devices"), new("Network#1", "Sub_Network"),
                new("Health#2", "Sub_Cleanup"), new("Bloatware#0", "Sub_Updates")
            },
            "Office Ribbon" => new SkinQuickAction[]
            {
                new("Health#2", "Sub_Cleanup"), new("System#1", "Sub_Reports"),
                new("Bloatware#0", "Sub_Updates"), new("Health#3", "Sub_Startup"),
                new("Network#0", "Sub_Security"), new("System#0", "Sub_Info")
            },
            _ => System.Array.Empty<SkinQuickAction>()
        };

        public static readonly IReadOnlyList<SkinInfo> All = new[]
        {
            new SkinInfo("Microsoft PC Manager", SkinNav.WideRail, false, 8, 0, true, true),
            // 6.2.5: το Windows Classic δείχνει ΞΑΝΑ τη λωρίδα καρτελών (ρητό αίτημα χρήστη) μαζί με τη μόνιμη γραμμή μενού.
            new SkinInfo("Windows Classic", SkinNav.Tabs, true, 0, 1, false, false),
            new SkinInfo("Windows 11 Settings", SkinNav.WideRail, false, 8, 0, true, false),
            new SkinInfo("Gaming Hub", SkinNav.CompactRail, false, 14, 0, false, false),
            new SkinInfo("Office Ribbon", SkinNav.Tabs, true, 2, 1, true, false),
        };

        public static SkinInfo? For(string themeName) => All.FirstOrDefault(s => s.ThemeName == themeName);

        public static bool IsSkin(string themeName) => For(themeName) != null;
    }
}
