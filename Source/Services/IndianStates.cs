namespace InterestCalculatorNative;

public sealed record IndianStateInfo(string Name, string Code)
{
    public override string ToString() => Name;
}

public static class IndianStates
{
    public static readonly IReadOnlyList<IndianStateInfo> All28States =
    [
        new("Andhra Pradesh", "37"),
        new("Arunachal Pradesh", "12"),
        new("Assam", "18"),
        new("Bihar", "10"),
        new("Chhattisgarh", "22"),
        new("Goa", "30"),
        new("Gujarat", "24"),
        new("Haryana", "06"),
        new("Himachal Pradesh", "02"),
        new("Jharkhand", "20"),
        new("Karnataka", "29"),
        new("Kerala", "32"),
        new("Madhya Pradesh", "23"),
        new("Maharashtra", "27"),
        new("Manipur", "14"),
        new("Meghalaya", "17"),
        new("Mizoram", "15"),
        new("Nagaland", "13"),
        new("Odisha", "21"),
        new("Punjab", "03"),
        new("Rajasthan", "08"),
        new("Sikkim", "11"),
        new("Tamil Nadu", "33"),
        new("Telangana", "36"),
        new("Tripura", "16"),
        new("Uttar Pradesh", "09"),
        new("Uttarakhand", "05"),
        new("West Bengal", "19")
    ];

    public static IndianStateInfo? FindByNameOrCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var clean = text.Trim();

        foreach (var st in All28States)
        {
            if (string.Equals(st.Name, clean, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(st.Code, clean, StringComparison.OrdinalIgnoreCase))
                return st;
        }

        // Handle combined strings like "Pali, Rajasthan (08)" or "Rajasthan (08)"
        foreach (var st in All28States)
        {
            if (clean.Contains(st.Name, StringComparison.OrdinalIgnoreCase))
                return st;
        }

        return null;
    }

    public static string ResolveStateCode(string? stateName, string? stateCode, string? gstin)
    {
        var code = (stateCode ?? "").Trim();
        if (code.Length == 1 && char.IsDigit(code[0]))
            code = "0" + code;
        if (code.Length == 2 && char.IsDigit(code[0]) && char.IsDigit(code[1]))
            return code;

        var byName = FindByNameOrCode(stateName);
        if (byName is not null)
            return byName.Code;

        var gst = (gstin ?? "").Trim();
        if (gst.Length >= 2 && char.IsDigit(gst[0]) && char.IsDigit(gst[1]))
            return gst[..2];

        return "";
    }

    public static (string City, IndianStateInfo? State) SplitCityAndState(string? cityStateText)
    {
        var raw = (cityStateText ?? "").Trim();
        if (raw.Length == 0) return ("", null);

        var matched = FindByNameOrCode(raw);
        if (matched is null) return (raw, null);

        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => !p.Contains(matched.Name, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(p, matched.Code, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return (string.Join(", ", parts), matched);
    }
}
