using System.Globalization;
using System.Text.RegularExpressions;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>
/// Iranian plate normalization shared by the reports UI and server. Mirrors
/// the dashboard JavaScript: bidi/zero-width characters are removed, digits
/// are unified, Arabic letter variants are mapped to Persian, "iran" is mapped
/// to "ایران", and searches match both component orders.
/// </summary>
public static class PersianPlateHelper
{
    private const string PersianDigits = "\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9";

    private static readonly Regex InvisiblePattern = new(
        @"[\u061C\u200B-\u200F\u202A-\u202E\u2060\u2066-\u2069\uFEFF\u0640\u064B-\u065F\u0670]",
        RegexOptions.Compiled);

    private static readonly Regex WhitespacePattern = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Display form: Persian digits, unified letters, single spaces.</summary>
    public static string NormalizeDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var cleaned = InvisiblePattern.Replace(value, string.Empty);
        cleaned = ConvertDigitsToPersian(cleaned);
        cleaned = UnifyLetters(cleaned);
        return WhitespacePattern.Replace(cleaned, " ").Trim();
    }

    /// <summary>
    /// Comparison form: ASCII digits, unified letters, lowercase "iran"
    /// converted to "ایران" and all whitespace removed.
    /// </summary>
    public static string NormalizeSearchCharacters(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var cleaned = InvisiblePattern.Replace(value, string.Empty);
        cleaned = NormalizeDigitsToAscii(cleaned);
        cleaned = UnifyLetters(cleaned);
        return cleaned.ToLowerInvariant().Replace("iran", "ایران");
    }

    /// <summary>
    /// Returns compact keys in the entered component order and in reversed
    /// component order, matching the dashboard's bidirectional plate search.
    /// </summary>
    public static (string Forward, string Reversed) BuildSearchKeys(string? value)
    {
        var normalized = NormalizeSearchCharacters(value);
        if (normalized.Length == 0)
        {
            return (string.Empty, string.Empty);
        }

        var tokens = WhitespacePattern.Split(normalized)
            .Where(token => token.Length > 0)
            .ToArray();

        var forward = string.Concat(tokens);
        var reversed = string.Concat(tokens.Reverse());
        return (forward, reversed);
    }

    public static bool TryParseCrimeCodeTokens(string? value, out IReadOnlyList<string> tokens)
    {
        tokens = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var normalized = NormalizeDigitsToAscii(InvisiblePattern.Replace(value, string.Empty));
        var parts = normalized.Split(
            new[] { ',', '\u060C', ';', '\u061B', '|', ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (part.Length == 0 || !part.All(character => character is >= '0' and <= '9'))
            {
                return false;
            }

            if (!result.Contains(part, StringComparer.Ordinal))
            {
                result.Add(part);
            }
        }

        tokens = result;
        return true;
    }

    public static string NormalizeDigitsToAscii(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (c >= '\u06F0' && c <= '\u06F9')
            {
                chars[i] = (char)('0' + (c - '\u06F0'));
            }
            else if (c >= '\u0660' && c <= '\u0669')
            {
                chars[i] = (char)('0' + (c - '\u0660'));
            }
        }

        return new string(chars);
    }

    private static string ConvertDigitsToPersian(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (c >= '0' && c <= '9')
            {
                chars[i] = PersianDigits[c - '0'];
            }
            else if (c >= '\u0660' && c <= '\u0669')
            {
                chars[i] = PersianDigits[c - '\u0660'];
            }
            else if (c >= '\u06F0' && c <= '\u06F9')
            {
                chars[i] = PersianDigits[c - '\u06F0'];
            }
        }

        return new string(chars);
    }

    private static string UnifyLetters(string value) =>
        value
            .Replace('\u064A', '\u06CC')
            .Replace('\u0649', '\u06CC')
            .Replace('\u0643', '\u06A9')
            .Replace('\u0629', '\u0647');

    public static bool IsAsciiDigits(string value) =>
        value.Length > 0 && value.All(c => c is >= '0' and <= '9');

    public static string ToInvariantString(int value) => value.ToString(CultureInfo.InvariantCulture);
}
