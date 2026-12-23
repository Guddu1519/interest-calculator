using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace InterestCalculatorNative;

public enum GstinValidationState
{
    Empty,
    IncompleteValid,
    Invalid,
    Valid
}

public readonly record struct GstinValidationResult(
    GstinValidationState State,
    string Normalized,
    string ErrorMessage,
    int ErrorPosition = -1);

/// <summary>
/// Offline positional + Mod-36 checksum validator scoped strictly to standard PAN-based Indian GSTINs (15 chars).
/// Does not cover TAN-based TDS/TCS, OIDAR non-resident, UIN, or temporary registration identifiers.
/// Format and checksum validation confirms structural validity only — not active registration status.
/// </summary>
public static class GstinValidator
{
    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    // Accepted state / UT / jurisdiction prefix codes:
    // - 01-38: Standard States & UTs (retains legacy 25 Daman & Diu, 28 undivided Andhra Pradesh)
    // - 96: Special cross-border / foreign jurisdiction prefix
    // - 97: Other Territory
    // - 99: Centre Jurisdiction
    private static readonly HashSet<string> ValidStateCodes = new(StringComparer.Ordinal)
    {
        "01","02","03","04","05","06","07","08","09","10",
        "11","12","13","14","15","16","17","18","19","20",
        "21","22","23","24","25","26","27","28","29","30",
        "31","32","33","34","35","36","37","38","96","97","99"
    };

    // Valid 4th character of PAN (position 6 of standard PAN-based GSTIN)
    private static readonly HashSet<char> ValidEntityTypes =
        ['P', 'C', 'H', 'F', 'A', 'T', 'B', 'L', 'J', 'G'];

    private static readonly ConditionalWeakTable<TextBox, object> _wired = new();
    private static readonly SolidColorBrush ErrorFgLight = new(Windows.UI.Color.FromArgb(255, 185, 28, 28));
    private static readonly SolidColorBrush ErrorFgDark = new(Windows.UI.Color.FromArgb(255, 252, 165, 165));

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return string.Concat(raw.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
    }

    public static char ComputeCheckCharacter(string first14)
    {
        if (string.IsNullOrEmpty(first14) || first14.Length != 14)
            throw new ArgumentException("Input to ComputeCheckCharacter must be exactly 14 characters.", nameof(first14));

        var factor = 2;
        var sum = 0;
        var n = Alphabet.Length; // 36
        for (var i = first14.Length - 1; i >= 0; i--)
        {
            var codePoint = Alphabet.IndexOf(first14[i]);
            if (codePoint < 0)
                throw new ArgumentException($"Invalid character '{first14[i]}' at position {i + 1} (expected 0–9 or A–Z).", nameof(first14));
            var addend = factor * codePoint;
            factor = factor == 2 ? 1 : 2;
            addend = (addend / n) + (addend % n);
            sum += addend;
        }
        var remainder = sum % n;
        var checkCodePoint = (n - remainder) % n;
        return Alphabet[checkCodePoint];
    }

    public static GstinValidationResult Validate(string? raw, bool allowEmpty = true)
    {
        var s = Normalize(raw);
        if (s.Length == 0)
        {
            return allowEmpty
                ? new GstinValidationResult(GstinValidationState.Empty, s, "")
                : new GstinValidationResult(GstinValidationState.Invalid, s, "GSTIN is required.", 1);
        }

        if (s.Length > 15)
        {
            return new GstinValidationResult(
                GstinValidationState.Invalid, s,
                $"GSTIN must be exactly 15 characters (currently {s.Length}).", 16);
        }

        // Positional validation character by character (no loose partial regex)
        for (var i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            var pos = i + 1;

            if (pos == 1)
            {
                if (!char.IsAsciiDigit(ch))
                    return Invalid(s, pos, "Position 1 must be a digit (state code).");
                if (ch is not ('0' or '1' or '2' or '3' or '9'))
                    return Invalid(s, pos, $"Invalid GST state code starting with '{ch}'.");
            }
            else if (pos == 2)
            {
                if (!char.IsAsciiDigit(ch))
                    return Invalid(s, pos, "Position 2 must be a digit (state code).");
                var code = s[..2];
                if (!ValidStateCodes.Contains(code))
                    return Invalid(s, pos, $"Invalid GST state code '{code}' (valid: 01–38, 96, 97, 99).");
            }
            else if (pos is >= 3 and <= 5)
            {
                if (!char.IsAsciiLetterUpper(ch))
                    return Invalid(s, pos, $"Position {pos} must be a letter A–Z.");
            }
            else if (pos == 6)
            {
                if (!char.IsAsciiLetterUpper(ch))
                    return Invalid(s, pos, "Position 6 (PAN entity type) must be a letter A–Z.");
                if (!ValidEntityTypes.Contains(ch))
                    return Invalid(s, pos, $"Invalid PAN entity type '{ch}' at position 6 (valid: P, C, H, F, A, T, B, L, J, G).");
            }
            else if (pos == 7)
            {
                if (!char.IsAsciiLetterUpper(ch))
                    return Invalid(s, pos, "Position 7 must be a letter A–Z.");
            }
            else if (pos is >= 8 and <= 11)
            {
                if (!char.IsAsciiDigit(ch))
                    return Invalid(s, pos, $"Position {pos} must be a digit 0–9.");
                if (pos == 11 && s.Substring(7, 4) == "0000")
                    return Invalid(s, 8, "PAN sequence number (positions 8–11) cannot be '0000' (valid: 0001–9999).");
            }
            else if (pos == 12)
            {
                if (!char.IsAsciiLetterUpper(ch))
                    return Invalid(s, pos, "Position 12 must be a letter A–Z.");
            }
            else if (pos == 13)
            {
                if (ch == '0' || (!char.IsAsciiDigit(ch) && !char.IsAsciiLetterUpper(ch)))
                    return Invalid(s, pos, "Position 13 must be 1–9 or A–Z (cannot be 0).");
            }
            else if (pos == 14)
            {
                if (ch != 'Z')
                    return Invalid(s, pos, "Position 14 must be 'Z' for standard GSTINs.");
            }
            else if (pos == 15)
            {
                if (!char.IsAsciiDigit(ch) && !char.IsAsciiLetterUpper(ch))
                    return Invalid(s, pos, "Position 15 (checksum) must be 0–9 or A–Z.");
                var expected = ComputeCheckCharacter(s[..14]);
                if (ch != expected)
                    return Invalid(s, pos, $"Checksum mismatch at position 15 (expected '{expected}', entered '{ch}').");
            }
        }

        return s.Length == 15
            ? new GstinValidationResult(GstinValidationState.Valid, s, "")
            : new GstinValidationResult(GstinValidationState.IncompleteValid, s, "");
    }

    public static GstinValidationResult ValidateForSave(string? raw, bool allowEmpty = true)
    {
        var r = Validate(raw, allowEmpty);
        if (r.State == GstinValidationState.IncompleteValid)
        {
            return new GstinValidationResult(
                GstinValidationState.Invalid,
                r.Normalized,
                $"Incomplete GSTIN ({r.Normalized.Length}/15 characters).",
                r.Normalized.Length + 1);
        }
        return r;
    }

    private static GstinValidationResult Invalid(string s, int pos, string msg) =>
        new(GstinValidationState.Invalid, s, msg, pos);

    public static void AttachLiveValidation(TextBox box, TextBlock? errorText = null, bool allowEmpty = true)
    {
        if (_wired.TryGetValue(box, out _)) return;
        _wired.Add(box, new object());

        var normalizing = false;
        void UpdateUi(GstinValidationResult res)
        {
            if (res.State == GstinValidationState.Invalid)
            {
                FieldValidation.MarkInvalid(box, () => Validate(box.Text, allowEmpty).State != GstinValidationState.Invalid);
                if (errorText is not null)
                {
                    errorText.Text = res.ErrorMessage;
                    errorText.Foreground = box.ActualTheme == ElementTheme.Dark ? ErrorFgDark : ErrorFgLight;
                    errorText.Visibility = Visibility.Visible;
                }
            }
            else
            {
                FieldValidation.Clear(box);
                if (errorText is not null)
                {
                    errorText.Text = "";
                    errorText.Visibility = Visibility.Collapsed;
                }
            }
        }

        box.TextChanged += (_, _) =>
        {
            if (normalizing) return;
            var raw = box.Text ?? "";
            var norm = Normalize(raw);
            if (raw != norm)
            {
                normalizing = true;
                var sel = box.SelectionStart;
                var diff = raw.Length - norm.Length;
                box.Text = norm;
                box.SelectionStart = Math.Clamp(sel - diff, 0, norm.Length);
                normalizing = false;
            }
            UpdateUi(Validate(norm, allowEmpty));
        };
    }
}
