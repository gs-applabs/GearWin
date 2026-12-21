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

    // Local presentation tokens only: the upstream Opsis dictionary remains pinned.
    internal sealed record SkinPresentation(double CardPadding, double ButtonX, double ButtonY,
        double TabX, double TabY, double ChipX, double ChipY, double MenuX, double MenuY,
        double GlyphSize, bool NeutralGlyphs);

    internal enum UpdateDeckDesign { Orbit, Command, Fluent }

    public static class SkinCatalog
    {
        // First-run recommendation, not an upgrade migration. Keep the existing
        // plain-theme fallback and every explicit saved choice intact.
        public const string RecommendedDefault = "Windows 11 Settings";

        // Independent of palette darkness: every theme pair keeps the same layout.
        internal static UpdateDeckDesign UpdateDeck(string? themeName) => themeName switch
        {
            "Gaming Hub" or "Cyberpunk" or "Matrix" or "RGB Gaming Rig" or
            "Circuit Board PCB" or "Synthwave Outrun" or "Steam Deck Dark" or
            "Windows Vista" or "Windows 7 Aero" or "Nordic Night" => UpdateDeckDesign.Orbit,
            "Windows Classic" or "Office Ribbon" or "Office 2007 (Aurora)" or
            "Windows 98 Retro" or "Windows XP Luna" or "Retro DOS Blue" or
            "Terminal DOS Green" or "GitHub Dark" or "VS Code Dark+" or
            "Solarized Dark" => UpdateDeckDesign.Command,
            _ => UpdateDeckDesign.Fluent
        };

        internal static SkinPresentation Presentation(string? themeName) => themeName switch
        {
            "Microsoft PC Manager" => new(16, 14, 9, 16, 9, 14, 8, 10, 7, 22, false),
            "Windows Classic" => new(12, 12, 6, 12, 7, 10, 6, 8, 5, 16, true),
            "Windows 11 Settings" => new(16, 14, 8, 16, 8, 12, 8, 10, 6, 20, true),
            "Gaming Hub" => new(16, 14, 9, 16, 9, 14, 8, 10, 7, 24, false),
            "Office Ribbon" => new(12, 12, 6, 14, 6, 12, 6, 10, 5, 18, true),
            _ => new(16, 14, 8, 18, 9, 16, 7, 10, 6, 20, false)
        };

        internal static Views.GlyphKind ActionGlyph(string route, string titleKey) => titleKey switch
        {
            "Sub_Devices" => Views.GlyphKind.Phone,
            "Sub_Reports" => Views.GlyphKind.Document,
            _ => route switch
            {
                "Health#2" => Views.GlyphKind.Broom,
                "Health#1" => Views.GlyphKind.Dial,
                "Health#3" => Views.GlyphKind.Bolt,
                "Health#0" => Views.GlyphKind.Heart,
                "Network#0" => Views.GlyphKind.Shield,
                "Network#1" => Views.GlyphKind.Globe,
                "Bloatware#0" => Views.GlyphKind.Package,
                "Bloatware#1" => Views.GlyphKind.Puzzle,
                "System#0" => Views.GlyphKind.Monitor,
                "System#1" => Views.GlyphKind.Tools,
                "GamesMedia#0" => Views.GlyphKind.Gamepad,
                _ => Views.GlyphKind.Gear
            }
        };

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
