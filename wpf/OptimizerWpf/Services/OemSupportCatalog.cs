namespace OptimizerWpf.Services;

// Fixed support destinations, not evidence that a package is applicable.
internal static class OemSupportCatalog
{
    internal static string? DriversPage(string? manufacturer) => manufacturer switch
    {
        "Dell" => "https://www.dell.com/support/home/en-us?app=drivers",
        "Lenovo" => "https://support.lenovo.com/gr/en/",
        "HP" => "https://support.hp.com/ie-en/drivers",
        "ASUS" => "https://www.asus.com/support/download-center/",
        "Acer" => "https://www.acer.com/us-en/gateway/support/drivers-and-manuals",
        "MSI" => "https://www.msi.com/support/download/",
        _ => null
    };
    internal static string ModelLabel(string? model)
    {
        if (string.IsNullOrWhiteSpace(model) || model.Length > 160) return "";
        foreach (var c in model) if (char.IsControl(c)) return "";
        return model.Trim();
    }
}
