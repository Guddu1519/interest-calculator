using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace InterestCalculatorNative;

public sealed record IndianBankInfo(string Name, string Code, string PrimaryHex, string AccentHex);

public static class IndianBanks
{
    public static readonly IReadOnlyList<IndianBankInfo> All =
    [
        // Public Sector Banks
        new("State Bank of India", "SBI", "#1B4E9B", "#00AEEF"),
        new("Punjab National Bank", "PNB", "#A20A3A", "#FDB913"),
        new("Bank of Baroda", "BOB", "#F26522", "#FFFFFF"),
        new("Canara Bank", "CNB", "#0091D5", "#FFC20E"),
        new("Union Bank of India", "UBI", "#C62828", "#1565C0"),
        new("Bank of India", "BOI", "#E85D04", "#003F88"),
        new("Indian Bank", "IB", "#0D47A1", "#FBC02D"),
        new("Central Bank of India", "CBI", "#00539F", "#E31E24"),
        new("Indian Overseas Bank", "IOB", "#1E4D8C", "#F58220"),
        new("UCO Bank", "UCO", "#0055A5", "#F7941D"),
        new("Bank of Maharashtra", "BOM", "#0066B3", "#F37021"),
        new("Punjab & Sind Bank", "PSB", "#1B5E20", "#FBC02D"),

        // Private Sector Banks
        new("HDFC Bank", "HDFC", "#004C8F", "#ED232A"),
        new("ICICI Bank", "ICICI", "#B02A30", "#F37E20"),
        new("Axis Bank", "AXIS", "#97144D", "#FFFFFF"),
        new("Kotak Mahindra Bank", "KOTAK", "#ED1C24", "#003366"),
        new("IndusInd Bank", "IIB", "#98272A", "#F5A623"),
        new("Yes Bank", "YES", "#005197", "#E31837"),
        new("IDFC FIRST Bank", "IDFC", "#9C1D26", "#FFFFFF"),
        new("Federal Bank", "FED", "#004B8D", "#F7B500"),
        new("South Indian Bank", "SIB", "#B71C1C", "#FFB300"),
        new("City Union Bank", "CUB", "#004B87", "#F37021"),
        new("Tamilnad Mercantile Bank", "TMB", "#7B1FA2", "#FBC02D"),
        new("RBL Bank", "RBL", "#1F3C88", "#E63946"),
        new("Bandhan Bank", "BDBL", "#1C3F94", "#E31E24"),
        new("IDBI Bank", "IDBI", "#007A5E", "#F58220"),
        new("Jammu & Kashmir Bank", "JKB", "#006B54", "#F9A825"),
        new("Karnataka Bank", "KBL", "#6A1B9A", "#F57C00"),
        new("DCB Bank", "DCB", "#004C97", "#E65100"),
        new("CSB Bank", "CSB", "#1565C0", "#EF6C00"),
        new("Dhanlaxmi Bank", "DLB", "#2E7D32", "#FBC02D"),

        // Small Finance Banks
        new("AU Small Finance Bank", "AU", "#5B2C6F", "#F39C12"),
        new("Equitas Small Finance Bank", "EQT", "#0D47A1", "#F58220"),
        new("Ujjivan Small Finance Bank", "UJJ", "#007A78", "#F7941D"),
        new("Jana Small Finance Bank", "JANA", "#E65100", "#1A237E"),
        new("Suryoday Small Finance Bank", "SURY", "#F57C00", "#0D47A1"),
        new("Utkarsh Small Finance Bank", "UTK", "#1B5E20", "#FBC02D"),
        new("ESAF Small Finance Bank", "ESAF", "#00695C", "#FBC02D"),
        new("Unity Small Finance Bank", "UNITY", "#1A237E", "#00ACC1"),
        new("Capital Small Finance Bank", "CSFB", "#004D40", "#FFB300"),
        new("Shivalik Small Finance Bank", "SHIV", "#283593", "#FF8F00"),

        // Payments Banks & Major Co-operative / Foreign Banks in India
        new("India Post Payments Bank", "IPPB", "#B71C1C", "#FBC02D"),
        new("Airtel Payments Bank", "AIRT", "#E40000", "#FFFFFF"),
        new("Paytm Payments Bank", "PPBL", "#002970", "#00BAF2"),
        new("Jio Payments Bank", "JIO", "#0A2885", "#00AEEF"),
        new("Saraswat Co-operative Bank", "SRCB", "#0D47A1", "#E65100"),
        new("Cosmos Co-operative Bank", "COSM", "#1565C0", "#FFB300"),
        new("HSBC India", "HSBC", "#DB0011", "#1A1A1A"),
        new("Standard Chartered Bank", "SCB", "#0072AA", "#21AA47"),
        new("DBS Bank India", "DBS", "#E31837", "#111111"),
        new("Deutsche Bank India", "DB", "#0018A8", "#FFFFFF"),
        new("Other Bank", "BANK", "#334155", "#94A3B8")
    ];

    public static IndianBankInfo Find(string? name) =>
        All.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? All[^1];

    public static bool HasLogo(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var match = All.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (match is null || match.Code == "BANK") return false;
        return File.Exists(Path.Combine(AppContext.BaseDirectory, "Assets", "BankLogos", $"{match.Code}.png"));
    }

    private static readonly ConcurrentDictionary<(string Code, int Size), byte[]> _pngCache = new();
    private static readonly Dictionary<(string Code, int Size), BitmapImage> _bitmapCache = new();

    public static byte[] CreateLogoPngBytes(string? bankName, int size = 64)
    {
        var bank = Find(bankName);
        return _pngCache.GetOrAdd((bank.Code, size), static key =>
        {
            var (code, sz) = key;
            var info = All.FirstOrDefault(b => b.Code == code) ?? All[^1];
            var assetPath = Path.Combine(AppContext.BaseDirectory, "Assets", "BankLogos", $"{code}.png");
            if (File.Exists(assetPath))
                return File.ReadAllBytes(assetPath);

            var primary = ColorTranslator.FromHtml(info.PrimaryHex);
            var accent = ColorTranslator.FromHtml(info.AccentHex);

            using var bmp = new Bitmap(sz, sz);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            var rect = new RectangleF(1, 1, sz - 2, sz - 2);
            using (var path = RoundedRect(rect, sz * 0.22f))
            using (var brush = new SolidBrush(primary))
            {
                g.FillPath(brush, path);
            }

            // Accent stripe at bottom
            using (var accentBrush = new SolidBrush(accent))
            {
                g.FillRectangle(accentBrush, sz * 0.16f, sz * 0.78f, sz * 0.68f, Math.Max(2f, sz * 0.08f));
            }

            // Bank short code centered
            var fontSize = code.Length switch
            {
                <= 2 => sz * 0.34f,
                3 => sz * 0.28f,
                4 => sz * 0.23f,
                _ => sz * 0.19f
            };
            using var font = new Font("Arial", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(code, font, textBrush, new RectangleF(0, sz * 0.06f, sz, sz * 0.72f), sf);

            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        });
    }

    public static BitmapImage CreateLogoBitmapImage(string? bankName, int size = 48)
    {
        var bank = Find(bankName);
        var key = (bank.Code, size);
        if (_bitmapCache.TryGetValue(key, out var cached))
            return cached;

        var bytes = CreateLogoPngBytes(bankName, size);
        using var ms = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.SetSource(ms.AsRandomAccessStream());
        _bitmapCache[key] = image;
        return image;
    }

    private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
