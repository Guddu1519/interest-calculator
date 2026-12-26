using System.Drawing;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InterestCalculatorNative;

public sealed class RemoteAppConfig
{
    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
    [JsonPropertyName("appTitle")] public string? AppTitle { get; set; }
    [JsonPropertyName("appSubtitle")] public string? AppSubtitle { get; set; }
    [JsonPropertyName("navBarColorHex")] public string? NavBarColorHex { get; set; }
    [JsonPropertyName("iconUrl")] public string? IconUrl { get; set; }
    [JsonPropertyName("bannerEnabled")] public bool BannerEnabled { get; set; }
    [JsonPropertyName("bannerText")] public string? BannerText { get; set; }
    [JsonPropertyName("bannerSeverity")] public string? BannerSeverity { get; set; }
    [JsonPropertyName("bannerLinkUrl")] public string? BannerLinkUrl { get; set; }
    [JsonPropertyName("flags")] public Dictionary<string, bool> Flags { get; set; } = [];
}

public sealed record RemoteConfigResult(RemoteAppConfig Config, string? IconPath, string Source);

public static class RemoteConfigService
{
    public const string DefaultConfigUrl =
        "https://raw.githubusercontent.com/Guddu1519/interest-calculator/main/remote-config.json";

    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "InterestCalculator",
        "remote-cache");

    private static readonly string CachedConfigPath = Path.Combine(CacheDir, "remote-config.json");
    private static readonly string LocalOverridePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "InterestCalculator",
        "remote-config.override.json");

    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public static RemoteAppConfig CurrentConfig { get; private set; } = new();

    public static bool IsFlagEnabled(string key, bool defaultValue = false) =>
        CurrentConfig.Flags is not null && CurrentConfig.Flags.TryGetValue(key, out var val) ? val : defaultValue;

    public static RemoteConfigResult LoadCached()
    {
        try
        {
            if (File.Exists(LocalOverridePath))
            {
                var cfg = ParseConfig(File.ReadAllText(LocalOverridePath));
                if (cfg is not null)
                {
                    CurrentConfig = cfg;
                    return new RemoteConfigResult(cfg, FindCachedIconPath(cfg.IconUrl), "local-override");
                }
            }
            if (File.Exists(CachedConfigPath))
            {
                var cfg = ParseConfig(File.ReadAllText(CachedConfigPath));
                if (cfg is not null)
                {
                    CurrentConfig = cfg;
                    return new RemoteConfigResult(cfg, FindCachedIconPath(cfg.IconUrl), "cache");
                }
            }
        }
        catch { }
        return new RemoteConfigResult(new RemoteAppConfig(), null, "default");
    }

    public static async Task<RemoteConfigResult?> FetchAndCacheAsync()
    {
        try
        {
            Directory.CreateDirectory(CacheDir);

            // Local override takes priority for instant on-device testing before pushing to GitHub
            if (File.Exists(LocalOverridePath))
            {
                var overrideCfg = ParseConfig(await File.ReadAllTextAsync(LocalOverridePath));
                if (overrideCfg is not null)
                {
                    var overrideIcon = await EnsureIconCachedAsync(overrideCfg.IconUrl);
                    CurrentConfig = overrideCfg;
                    return new RemoteConfigResult(overrideCfg, overrideIcon, "local-override");
                }
            }

            using var req = new HttpRequestMessage(HttpMethod.Get, $"{DefaultConfigUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
            req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            req.Headers.UserAgent.ParseAdd("MTMInterestCalculator/2.0");

            using var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;

            var json = await resp.Content.ReadAsStringAsync();
            if (json.Length > 64 * 1024) return null; // safety limit

            var cfg = ParseConfig(json);
            if (cfg is null) return null;

            await File.WriteAllTextAsync(CachedConfigPath, json, Encoding.UTF8);
            var iconPath = await EnsureIconCachedAsync(cfg.IconUrl);
            CurrentConfig = cfg;
            return new RemoteConfigResult(cfg, iconPath, "remote");
        }
        catch
        {
            return null;
        }
    }

    private static RemoteAppConfig? ParseConfig(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<RemoteAppConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch { return null; }
    }

    private static string? FindCachedIconPath(string? iconUrl)
    {
        if (string.IsNullOrWhiteSpace(iconUrl)) return null;
        var path = GetIconCachePath(iconUrl);
        return File.Exists(path) ? path : null;
    }

    private static string GetIconCachePath(string iconUrl)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(iconUrl.Trim())))[..16].ToLowerInvariant();
        return Path.Combine(CacheDir, $"icon_{hash}.ico");
    }

    private static async Task<string?> EnsureIconCachedAsync(string? iconUrl)
    {
        if (string.IsNullOrWhiteSpace(iconUrl)) return null;
        var trimmed = iconUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;

        Directory.CreateDirectory(CacheDir);
        var icoPath = GetIconCachePath(trimmed);
        if (File.Exists(icoPath)) return icoPath;

        try
        {
            using var resp = await _http.GetAsync(uri);
            if (!resp.IsSuccessStatusCode) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length < 64 || bytes.Length > 2 * 1024 * 1024) return null;

            // Validate ICO header (00 00 01 00)
            if (bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0x01 && bytes[3] == 0x00)
            {
                await File.WriteAllBytesAsync(icoPath, bytes);
                return icoPath;
            }

            // Validate PNG header (89 50 4E 47) and wrap into a clean ICO for AppWindow.SetIcon
            if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            {
                using var ms = new MemoryStream(bytes);
                using var img = Image.FromStream(ms);
                using var bmp = new Bitmap(img, new Size(256, 256));
                using var pngMs = new MemoryStream();
                bmp.Save(pngMs, System.Drawing.Imaging.ImageFormat.Png);
                var pngBytes = pngMs.ToArray();

                await using var fs = File.Create(icoPath);
                using var bw = new BinaryWriter(fs);
                // ICONDIR
                bw.Write((short)0);
                bw.Write((short)1); // ICO type
                bw.Write((short)1); // 1 image
                // ICONDIRENTRY
                bw.Write((byte)0);  // 256px width
                bw.Write((byte)0);  // 256px height
                bw.Write((byte)0);  // color palette
                bw.Write((byte)0);  // reserved
                bw.Write((short)1); // color planes
                bw.Write((short)32);// bits per pixel
                bw.Write(pngBytes.Length);
                bw.Write(22);       // offset
                bw.Write(pngBytes);
                return icoPath;
            }
        }
        catch { }
        return null;
    }

    public static bool TryParseHexColor(string? hex, out Windows.UI.Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length != 6) return false;
        try
        {
            var r = Convert.ToByte(clean[..2], 16);
            var g = Convert.ToByte(clean[2..4], 16);
            var b = Convert.ToByte(clean[4..6], 16);
            color = Windows.UI.Color.FromArgb(255, r, g, b);
            return true;
        }
        catch { return false; }
    }
}
