using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

/// <summary>
/// Iranian plate normalization shared by the reports UI and server. Mirrors
/// the dashboard JavaScript: bidi/zero-width characters are removed, digits
/// are unified, Arabic letter variants are mapped to Persian, "iran" is mapped
/// to "ایران", and searches match plate sections independently of their order.
/// </summary>
public static class PersianPlateHelper
{
    public const string IranLabel = "ایران";

    private const string PersianDigits = "\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9";

    private static readonly Regex InvisiblePattern = new(
        @"[\u061C\u200B-\u200F\u202A-\u202E\u2060\u2066-\u2069\uFEFF\u0640\u064B-\u065F\u0670]",
        RegexOptions.Compiled);

    private static readonly Regex WhitespacePattern = new(@"\s+", RegexOptions.Compiled);

    private static readonly (char From, char To)[] LetterNormalizations =
    {
        ('\u064A', '\u06CC'), // Arabic yeh -> Persian yeh
        ('\u0649', '\u06CC'), // Alef maksura -> Persian yeh
        ('\u0626', '\u06CC'), // Persian/Arabic hamza-on-yeh -> Persian yeh
        ('\u0643', '\u06A9'), // Arabic kaf -> Persian kaf
        ('\u0629', '\u0647'), // Teh marbuta -> heh
        ('\u06C0', '\u0647'), // Heh with yeh above -> heh
        ('\u06C1', '\u0647'), // Heh goal -> heh
        ('\u06BE', '\u0647'), // Doachashmee heh -> heh
        ('\u0623', '\u0627'), // Alef with hamza above -> alef
        ('\u0625', '\u0627'), // Alef with hamza below -> alef
        ('\u0622', '\u0627'), // Alef with madda -> alef
        ('\u0671', '\u0627'), // Alef wasla -> alef
        ('\u0624', '\u0648')  // Waw with hamza -> waw
    };

    internal static IReadOnlyList<(char From, char To)> CharacterNormalizations => LetterNormalizations;

    /// <summary>
    /// Display form: Persian digits, unified letters, single spaces and the
    /// canonical logical order Part1 + ایران + Part2 + Letter + Part3. This is
    /// intentionally separate from search normalization and never changes the
    /// stored/raw plate value.
    /// </summary>
    public static string NormalizeDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var cleaned = InvisiblePattern.Replace(value, string.Empty);
        cleaned = ConvertDigitsToPersian(cleaned);
        cleaned = UnifyLetters(cleaned);
        cleaned = cleaned.Replace("IRAN", IranLabel, StringComparison.OrdinalIgnoreCase);
        cleaned = WhitespacePattern.Replace(cleaned, " ").Trim();
        if (cleaned.Length == 0)
        {
            return string.Empty;
        }

        var asciiDigits = NormalizeDigitsToAscii(cleaned);
        return TryFormatLogicalDisplay(asciiDigits, out var formatted) ? formatted : cleaned;
    }

    private static bool TryFormatLogicalDisplay(string value, out string formatted)
    {
        formatted = string.Empty;
        var iranIndex = value.IndexOf(IranLabel, StringComparison.Ordinal);
        if (iranIndex >= 0)
        {
            var part1 = CompactLettersAndDigits(value[..iranIndex]);
            var tail = CompactLettersAndDigits(value[(iranIndex + IranLabel.Length)..]);
            if (!part1.All(IsAsciiDigitChar) ||
                !TrySplitTail(tail, out var part2, out var letter, out var part3))
            {
                return false;
            }

            formatted = ComposeDisplay(part1, part2, letter, part3, includeIran: true);
            return formatted.Length > 0;
        }

        // Tolerate values without the country label or with compact sections:
        // digits(part1+part2) + letter + digits(part3). The country label is
        // re-inserted between Part1 and Part2 for display only.
        var compact = CompactLettersAndDigits(value);
        if (compact.Length == 0 ||
            !TrySplitCompactPlate(compact, out var compactPart1, out var compactPart2, out var compactLetter, out var compactPart3))
        {
            return false;
        }

        formatted = ComposeDisplay(compactPart1, compactPart2, compactLetter, compactPart3, includeIran: true);
        return formatted.Length > 0;
    }

    private static bool TrySplitTail(
        string tail,
        out string part2,
        out string letter,
        out string part3)
    {
        part2 = string.Empty;
        letter = string.Empty;
        part3 = string.Empty;
        if (tail.Length == 0)
        {
            return true;
        }

        var index = 0;
        while (index < tail.Length && IsAsciiDigitChar(tail[index]))
        {
            index++;
        }

        var leading = tail[..index];
        var letterStart = index;
        while (index < tail.Length && char.IsLetter(tail[index]))
        {
            index++;
        }

        letter = tail[letterStart..index];
        var trailingStart = index;
        while (index < tail.Length && IsAsciiDigitChar(tail[index]))
        {
            index++;
        }

        var trailing = tail[trailingStart..index];
        if (index != tail.Length || letter.Length > 1)
        {
            return false;
        }

        if (leading.Length == 2 && letter.Length == 1 && trailing.Length == 3)
        {
            // Legacy/swapped section order: the three-digit Part2 belongs
            // before Iran's following letter and the two-digit Part3 after it.
            part2 = trailing;
            part3 = leading;
            return true;
        }

        if (leading.Length == 5 && trailing.Length == 0 && letter.Length == 1)
        {
            part2 = leading[..3];
            part3 = leading[3..];
            return true;
        }

        if (leading.Length <= 3 && trailing.Length <= 2)
        {
            part2 = leading;
            part3 = trailing;
            return true;
        }

        if (leading.Length == 5 && letter.Length == 0 && trailing.Length == 0)
        {
            part2 = leading[..3];
            part3 = leading[3..];
            return true;
        }

        if (leading.Length > 3 && letter.Length == 0 && trailing.Length == 0)
        {
            part2 = leading[..3];
            part3 = leading[3..];
            return part3.Length <= 2;
        }

        return false;
    }

    private static bool TrySplitCompactPlate(
        string compact,
        out string part1,
        out string part2,
        out string letter,
        out string part3)
    {
        part1 = string.Empty;
        part2 = string.Empty;
        letter = string.Empty;
        part3 = string.Empty;

        var index = 0;
        while (index < compact.Length && IsAsciiDigitChar(compact[index]))
        {
            index++;
        }

        var leading = compact[..index];
        var letterStart = index;
        while (index < compact.Length && char.IsLetter(compact[index]))
        {
            index++;
        }

        letter = compact[letterStart..index];
        var trailingStart = index;
        while (index < compact.Length && IsAsciiDigitChar(compact[index]))
        {
            index++;
        }

        var trailing = compact[trailingStart..index];
        if (index != compact.Length ||
            letter.Length != 1 ||
            leading.Length == 0)
        {
            return false;
        }

        if (leading.Length == 5)
        {
            part1 = leading[..2];
            part2 = leading[2..];
            part3 = trailing;
            return trailing.Length == 0 || trailing.Length == 2;
        }

        if (leading.Length == 2)
        {
            part1 = leading;
            part3 = trailing;
            return trailing.Length == 0 || trailing.Length == 2;
        }

        if (leading.Length == 3)
        {
            part2 = leading;
            part3 = trailing;
            return trailing.Length == 0 || trailing.Length == 2;
        }

        return false;
    }

    private static string ComposeDisplay(
        string part1,
        string part2,
        string letter,
        string part3,
        bool includeIran)
    {
        var parts = new List<string>(5);
        if (part1.Length > 0)
        {
            parts.Add(ConvertDigitsToPersian(part1));
        }

        if (includeIran &&
            (part1.Length > 0 || part2.Length > 0 || letter.Length > 0 || part3.Length > 0))
        {
            parts.Add(IranLabel);
        }

        if (part2.Length > 0)
        {
            parts.Add(ConvertDigitsToPersian(part2));
        }

        if (letter.Length > 0)
        {
            parts.Add(UnifyLetters(letter));
        }

        if (part3.Length > 0)
        {
            parts.Add(ConvertDigitsToPersian(part3));
        }

        return string.Join(" ", parts);
    }

    private static string CompactLettersAndDigits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    private static bool IsAsciiDigitChar(char character) =>
        character is >= '0' and <= '9';

    /// <summary>
    /// Search form: ASCII digits, unified letters, lowercase and Latin "iran"
    /// mapped to "ایران". Whitespace and separators are left intact so callers
    /// can tokenize queries or strip everything for comparison.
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
    /// Splits a plate query into normalized meaningful tokens (digits, letters
    /// and the "ایران" label). Whitespace/separator characters are ignored and
    /// compact input is also split at digit/letter boundaries, so full,
    /// partial and section-order-independent searches all share one strategy.
    /// </summary>
    public static IReadOnlyList<string> BuildSearchTokens(string? value)
    {
        var normalized = NormalizeSearchCharacters(value);
        if (normalized.Length == 0)
        {
            return Array.Empty<string>();
        }

        var tokens = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = new StringBuilder();
        bool? currentIsDigit = null;

        void AddToken(string token)
        {
            if (token.Length > 0 && seen.Add(token))
            {
                tokens.Add(token);
            }
        }

        void FlushCurrent()
        {
            if (current.Length == 0)
            {
                return;
            }

            var token = current.ToString();
            var wasDigit = currentIsDigit == true;
            if (wasDigit && token.Length == 4)
            {
                // Adjacent two-digit end sections can touch when a compact
                // reordered query has no delimiter between them; no Iranian
                // plate section contains four digits.
                AddToken(token[..2]);
                AddToken(token[2..]);
            }
            else
            {
                AddToken(token);
            }

            current.Clear();
            currentIsDigit = null;
        }

        for (var i = 0; i < normalized.Length;)
        {
            if (string.CompareOrdinal(normalized, i, IranLabel, 0, IranLabel.Length) == 0)
            {
                FlushCurrent();
                AddToken(IranLabel);
                i += IranLabel.Length;
                continue;
            }

            var character = normalized[i];
            var isDigit = character is >= '0' and <= '9';
            if (!char.IsLetterOrDigit(character))
            {
                FlushCurrent();
                i++;
                continue;
            }

            if (current.Length > 0 && currentIsDigit != isDigit)
            {
                FlushCurrent();
            }

            current.Append(character);
            currentIsDigit = isDigit;
            i++;
        }

        FlushCurrent();
        return tokens;
    }

    /// <summary>
    /// Comparison form used for stored plates: search characters with all
    /// whitespace, separators and invisible formatting removed.
    /// </summary>
    public static string NormalizeSearchComparison(string? value)
    {
        var normalized = NormalizeSearchCharacters(value);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Matches independently of component order: every requested plate token
    /// must appear in the normalized stored plate. An empty query matches all.
    /// </summary>
    public static bool MatchesStoredPlate(string? storedPlate, string? searchInput)
    {
        var tokens = BuildSearchTokens(searchInput);
        if (tokens.Count == 0)
        {
            return true;
        }

        var normalizedPlate = NormalizeSearchComparison(storedPlate);
        return normalizedPlate.Length > 0 &&
               tokens.All(token => normalizedPlate.Contains(token, StringComparison.Ordinal));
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

    /// <summary>
    /// Normalizes one user-entered plate section: invisible marks removed,
    /// Persian/Arabic/English digits converted to ASCII, Arabic/Persian letter
    /// variants unified, "iran" mapped to "ایران", and optional whitespace or
    /// separator characters ignored. Input fields themselves are never edited.
    /// </summary>
    public static string NormalizeSectionQuery(string? value)
    {
        var normalized = NormalizeSearchCharacters(value);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (char.IsWhiteSpace(character) || IsOptionalSeparator(character))
            {
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Extracts the four logical sections from the standard stored plate
    /// compact form part1(2) + ایران(5) + part2(3) + letter(1) + part3(2).
    /// For example "۶۸ ایران ۱۱۴ ع ۹۸" becomes part1=68, letter=ع,
    /// part2=114, part3=98. Malformed/blank values yield empty sections.
    /// </summary>
    public static PlateSections ExtractPlateSections(string? storedPlate)
    {
        var compact = NormalizeSearchComparison(storedPlate);
        if (compact.Length < 13)
        {
            return PlateSections.Empty;
        }

        return new PlateSections(
            Part1: compact[..2],
            Letter: compact.Substring(10, 1),
            Part2: compact.Substring(7, 3),
            Part3: compact.Substring(11, 2));
    }

    /// <summary>
    /// Matches independently entered plate sections against the stored plate.
    /// Search Part1 matches stored Part3 and search Part3 matches stored Part1;
    /// Letter and Part2 match their corresponding stored sections. Empty/whitespace
    /// fields are ignored, populated fields are combined with AND, and numeric
    /// sections support partial matching within their matched stored section only.
    /// </summary>
    public static bool MatchesPlateSections(
        string? storedPlate,
        string? part1,
        string? letter,
        string? part2,
        string? part3)
    {
        var queryPart1 = NormalizeSectionQuery(part1);
        var queryLetter = NormalizeSectionQuery(letter);
        var queryPart2 = NormalizeSectionQuery(part2);
        var queryPart3 = NormalizeSectionQuery(part3);

        if (queryPart1.Length == 0 &&
            queryLetter.Length == 0 &&
            queryPart2.Length == 0 &&
            queryPart3.Length == 0)
        {
            return true;
        }

        var sections = ExtractPlateSections(storedPlate);
        if (sections.IsEmpty)
        {
            return false;
        }

        return (queryPart1.Length == 0 || sections.Part3.Contains(queryPart1, StringComparison.Ordinal)) &&
               (queryLetter.Length == 0 || sections.Letter.Contains(queryLetter, StringComparison.Ordinal)) &&
               (queryPart2.Length == 0 || sections.Part2.Contains(queryPart2, StringComparison.Ordinal)) &&
               (queryPart3.Length == 0 || sections.Part1.Contains(queryPart3, StringComparison.Ordinal));
    }

    private static bool IsOptionalSeparator(char character) => character switch
    {
        '-' or '/' or '\\' or '|' or '_' or '.' or ',' or
            '\u060C' or ';' or '\u061B' or ':' or '\u066C' or '\u066B' or
            '\u00AD' or '\u00B7' or '\u2022' or '\u2013' or '\u2014' => true,
        _ => false
    };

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

    private static string UnifyLetters(string value)
    {
        foreach (var (from, to) in LetterNormalizations)
        {
            value = value.Replace(from, to);
        }

        return value;
    }

    public static bool IsAsciiDigits(string value) =>
        value.Length > 0 && value.All(c => c is >= '0' and <= '9');

    public static string ToInvariantString(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Logical sections of a normalized stored Iranian plate.</summary>
public sealed record PlateSections(string Part1, string Letter, string Part2, string Part3)
{
    public static PlateSections Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    public bool IsEmpty =>
        Part1.Length == 0 &&
        Letter.Length == 0 &&
        Part2.Length == 0 &&
        Part3.Length == 0;
}
