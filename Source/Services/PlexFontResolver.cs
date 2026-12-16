using PdfSharp.Fonts;

namespace InterestCalculatorNative;

public sealed class PlexFontResolver : IFontResolver
{
    public static readonly PlexFontResolver Instance = new();
    private static bool _registered;
    private static readonly object LockObj = new();

    private static byte[]? _plexRegular;
    private static byte[]? _plexBold;

    public static void EnsureRegistered()
    {
        if (_registered) return;
        lock (LockObj)
        {
            if (_registered) return;
            if (GlobalFontSettings.FontResolver is null)
                GlobalFontSettings.FontResolver = Instance;
            _registered = true;
        }
    }

    public byte[]? GetFont(string faceName)
    {
        if (faceName == "IBMPlexSans#Bold")
            return _plexBold ??= LoadAssetOrFallback("IBMPlexSans-Bold.ttf", "arialbd.ttf");
        if (faceName == "IBMPlexSans#Regular")
            return _plexRegular ??= LoadAssetOrFallback("IBMPlexSans-Regular.ttf", "arial.ttf");

        // Delegate standard Windows system fonts
        var winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        var file = faceName switch
        {
            "Arial#Bold" => "arialbd.ttf",
            "Arial#Italic" => "ariali.ttf",
            "Arial#BoldItalic" => "arialbi.ttf",
            "Arial#Regular" => "arial.ttf",
            "Segoe UI#Bold" => "segoeuib.ttf",
            "Segoe UI#Italic" => "segoeuii.ttf",
            "Segoe UI#BoldItalic" => "segoeuiz.ttf",
            "Segoe UI#Regular" => "segoeui.ttf",
            "Calibri#Bold" => "calibrib.ttf",
            "Calibri#Italic" => "calibrii.ttf",
            "Calibri#BoldItalic" => "calibriz.ttf",
            "Calibri#Regular" => "calibri.ttf",
            "Times New Roman#Bold" => "timesbd.ttf",
            "Times New Roman#Italic" => "timesi.ttf",
            "Times New Roman#BoldItalic" => "timesbi.ttf",
            "Times New Roman#Regular" => "times.ttf",
            "Georgia#Bold" => "georgiab.ttf",
            "Georgia#Italic" => "georgiai.ttf",
            "Georgia#BoldItalic" => "georgiaz.ttf",
            "Georgia#Regular" => "georgia.ttf",
            "Consolas#Bold" => "consolab.ttf",
            "Consolas#Italic" => "consolai.ttf",
            "Consolas#BoldItalic" => "consolaz.ttf",
            "Consolas#Regular" => "consola.ttf",
            _ => "arial.ttf"
        };
        var path = Path.Combine(winFonts, file);
        if (File.Exists(path)) return File.ReadAllBytes(path);
        var fallback = Path.Combine(winFonts, "arial.ttf");
        return File.Exists(fallback) ? File.ReadAllBytes(fallback) : null;
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var fam = (familyName ?? "").Trim();
        if (fam.Equals("IBM Plex Sans", StringComparison.OrdinalIgnoreCase))
            return new FontResolverInfo(isBold ? "IBMPlexSans#Bold" : "IBMPlexSans#Regular");

        var canon = fam switch
        {
            _ when fam.Equals("Segoe UI", StringComparison.OrdinalIgnoreCase) => "Segoe UI",
            _ when fam.Equals("Calibri", StringComparison.OrdinalIgnoreCase) => "Calibri",
            _ when fam.Equals("Times New Roman", StringComparison.OrdinalIgnoreCase) => "Times New Roman",
            _ when fam.Equals("Georgia", StringComparison.OrdinalIgnoreCase) => "Georgia",
            _ when fam.Equals("Consolas", StringComparison.OrdinalIgnoreCase) => "Consolas",
            _ => "Arial"
        };

        var suffix = (isBold, isItalic) switch
        {
            (true, true) => "BoldItalic",
            (true, false) => "Bold",
            (false, true) => "Italic",
            _ => "Regular"
        };
        return new FontResolverInfo($"{canon}#{suffix}");
    }

    private static byte[]? LoadAssetOrFallback(string assetName, string winFallback)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", assetName),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts", assetName)
        };
        foreach (var p in candidates)
            if (File.Exists(p)) return File.ReadAllBytes(p);

        var sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), winFallback);
        return File.Exists(sys) ? File.ReadAllBytes(sys) : null;
    }
}
