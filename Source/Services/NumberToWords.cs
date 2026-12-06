namespace InterestCalculatorNative;

public static class NumberToWords
{
    private static readonly string[] Ones =
    [
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine",
        "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"
    ];

    private static readonly string[] Tens =
    [
        "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"
    ];

    private static string ConvertWhole(long n)
    {
        if (n < 20) return Ones[n];
        if (n < 100) return Tens[n / 10] + (n % 10 != 0 ? " " + ConvertWhole(n % 10) : "");

        ReadOnlySpan<(long Value, string Label)> units =
        [
            (10_000_000, "Crore"),
            (100_000, "Lakh"),
            (1_000, "Thousand"),
            (100, "Hundred")
        ];

        foreach (var (value, label) in units)
        {
            if (n >= value)
                return ConvertWhole(n / value) + " " + label + (n % value != 0 ? " " + ConvertWhole(n % value) : "");
        }

        return "";
    }

    public static string Rupees(decimal amount)
    {
        var totalPaise = (long)Math.Round(Math.Max(0, amount) * 100m, MidpointRounding.AwayFromZero);
        var rupees = totalPaise / 100;
        var paise = totalPaise % 100;
        return "Rupees " + ConvertWhole(rupees) + (paise != 0 ? $" and {ConvertWhole(paise)} Paise" : "") + " Only";
    }
}
