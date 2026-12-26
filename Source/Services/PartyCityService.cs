using System.Text.Json;
using System.Text.Json.Serialization;

namespace InterestCalculatorNative;

public sealed record PartyCityEntry(
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("pincode")] string Pincode)
{
    public string DisplayLabel => $"{City}, {State} ({Pincode})";
}

public static class PartyCityService
{
    private static readonly object _loadLock = new();
    private static List<PartyCityEntry>? _entries;

    private static void EnsureLoaded()
    {
        if (_entries is not null) return;
        lock (_loadLock)
        {
            if (_entries is not null) return;
            var list = new List<PartyCityEntry>();
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Data", "party_cities.json");
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    var parsed = JsonSerializer.Deserialize<List<PartyCityEntry>>(json);
                    if (parsed is not null)
                        list.AddRange(parsed.Where(e => !string.IsNullOrWhiteSpace(e.City)));
                }
            }
            catch { }
            _entries = list;
        }
    }

    public static PartyCityEntry? LookupByPincode(string? pin)
    {
        var clean = (pin ?? "").Trim();
        if (clean.Length != 6 || clean[0] == '0' || !clean.All(char.IsDigit)) return null;
        EnsureLoaded();
        return _entries?.FirstOrDefault(e => string.Equals(e.Pincode.Trim(), clean, StringComparison.Ordinal));
    }

    public static List<PartyCityEntry> Search(string? query, int limit = 15)
    {
        var q = (query ?? "").Trim();
        if (q.Length == 0) return [];
        EnsureLoaded();
        if (_entries is null || _entries.Count == 0) return [];

        var starts = _entries
            .Where(e => e.City.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.City, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();

        if (starts.Count < limit)
        {
            var seen = new HashSet<string>(starts.Select(s => $"{s.City}|{s.Pincode}"), StringComparer.OrdinalIgnoreCase);
            var contains = _entries
                .Where(e => !seen.Contains($"{e.City}|{e.Pincode}") && e.City.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.City, StringComparer.OrdinalIgnoreCase)
                .Take(limit - starts.Count);
            starts.AddRange(contains);
        }
        return starts;
    }
}
