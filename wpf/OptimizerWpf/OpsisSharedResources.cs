using System;
using System.Windows;

namespace OptimizerWpf;

// The existing GearWin palette bridge remains the sole active palette owner.
// Candidate builds load the actual shared WPF resource contract; normal builds
// keep the existing packaged fallback. No silent fallback after a QA failure.
public sealed class OpsisSharedResources : ResourceDictionary
{
    internal static bool UsesSharedCandidate
    {
        get
        {
#if OPSIS_WPF_CANDIDATE
            return true;
#else
            return false;
#endif
        }
    }

    public OpsisSharedResources()
    {
#if OPSIS_WPF_CANDIDATE
        _ = typeof(Opsis.UI.Wpf.ThemeScope).Assembly;
        MergedDictionaries.Add(Load("/Opsis.UI.Wpf;component/Themes/opsis-ui6-midnight.xaml"));
        MergedDictionaries.Add(Load("/Opsis.UI.Wpf;component/Themes/Controls.xaml"));
#else
        MergedDictionaries.Add(Load("/GearWin;component/Themes/OpsisUI6Midnight.xaml"));
#endif
    }

    private static ResourceDictionary Load(string path) => new() { Source = new Uri(path, UriKind.Relative) };
}
