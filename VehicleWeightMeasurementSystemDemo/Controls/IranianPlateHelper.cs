using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VehicleWeightMeasurementSystemDemo.Controls
{
    /// <summary>
    /// Logical sections of an Iranian vehicle plate, in the standard display
    /// order: part1 (2 digits), Iran, part2 (3 digits), letter, part3 (2 digits).
    /// Digit sections are stored as ASCII digits and letters in canonical Persian form.
    /// </summary>
    public readonly record struct PlateSections(string Part1, string Part2, string Letter, string Part3)
    {
        public bool IsEmpty =>
            string.IsNullOrEmpty(Part1) &&
            string.IsNullOrEmpty(Part2) &&
            string.IsNullOrEmpty(Letter) &&
            string.IsNullOrEmpty(Part3);
    }

    /// <summary>
    /// Iranian plate display formatting, comparison normalization, parsing and
    /// search matching. Display strings are never used directly for database
    /// comparison; <see cref="NormalizeForComparison"/> produces the canonical
    /// compact key used for matching.
    /// </summary>
    public static class IranianPlateHelper
    {
        public const string IranLabel = "ایران";
        public const string DisplaySeparator = " | ";

        private const string PersianDigits = "۰۱۲۳۴۵۶۷۸۹";
        private const string ArabicDigits = "٠١٢٣٤٥٦٧٨٩";
        private const string EnglishDigits = "0123456789";

        private static readonly IReadOnlyDictionary<char, char> DigitMap = BuildDigitMap();
        private static readonly IReadOnlyDictionary<char, char> LetterMap = BuildLetterMap();

        // Characters that carry no plate meaning for comparison. Whitespace,
        // separators, bidi/zero-width controls, tatweel and Arabic diacritics
        // are all ignored while the actual letters and digits are preserved.
        private static readonly char[] RemovedCharacters =
        {
            ' ', '\t', '\r', '\n', '\f', '\v',
            '\u00A0', '\u1680', '\u2000', '\u2001', '\u2002', '\u2003',
            '\u2004', '\u2005', '\u2006', '\u2007', '\u2008', '\u2009',
            '\u200A', '\u2028', '\u2029', '\u202F', '\u205F', '\u3000',
            '\u00AD', '\u061C', '\u200B', '\u200C', '\u200D', '\u200E',
            '\u200F', '\u202A', '\u202B', '\u202C', '\u202D', '\u202E',
            '\u2060', '\u2066', '\u2067', '\u2068', '\u2069', '\uFEFF',
            '\u0640', '\u064B', '\u064C', '\u064D', '\u064E', '\u064F',
            '\u0650', '\u0651', '\u0652', '\u0653', '\u0654', '\u0655',
            '\u0656', '\u0657', '\u0658', '\u0659', '\u065A', '\u065B',
            '\u065C', '\u065D', '\u065E', '\u065F', '\u0670',
            '-', '/', '\\', '|', '_', '.', ',', '،', ';', '؛', ':',
            '·', '•', '‐', '‑', '‒', '–', '—', '―'
        };

        private static readonly HashSet<char> RemovedCharSet = new(RemovedCharacters);

        private static readonly char[] PlateLetters =
        {
            'ا', 'ب', 'پ', 'ت', 'ث', 'ج', 'چ', 'ح', 'خ', 'د', 'ذ', 'ر', 'ز',
            'ژ', 'س', 'ش', 'ص', 'ض', 'ط', 'ظ', 'ع', 'غ', 'ف', 'ق', 'ک', 'گ',
            'ل', 'م', 'ن', 'و', 'ه', 'ی'
        };

        private static readonly HashSet<char> PlateLetterSet = new(PlateLetters);

        /// <summary>
        /// SQL-side replacement steps that mirror <see cref="NormalizeForComparison"/>
        /// (before the final lower-case + "iran" mapping). Used to build a
        /// translatable EF expression instead of loading rows into memory.
        /// </summary>
        internal static IReadOnlyList<(string OldValue, string NewValue)> SqlReplacements { get; } =
            BuildSqlReplacements();

        private static IReadOnlyDictionary<char, char> BuildDigitMap()
        {
            var map = new Dictionary<char, char>(30);
            for (int i = 0; i < 10; i++)
            {
                map[PersianDigits[i]] = EnglishDigits[i];
                map[ArabicDigits[i]] = EnglishDigits[i];
            }
            return map;
        }

        private static IReadOnlyDictionary<char, char> BuildLetterMap()
        {
            // Arabic letter forms → canonical Persian plate letters.
            return new Dictionary<char, char>
            {
                ['ي'] = 'ی', // Arabic yeh
                ['ى'] = 'ی', // Alef maksura
                ['ئ'] = 'ی',
                ['ك'] = 'ک', // Arabic kaf
                ['ة'] = 'ه', // Teh marbuta
                ['ۀ'] = 'ه',
                ['ہ'] = 'ه',
                ['ھ'] = 'ه',
                ['أ'] = 'ا',
                ['إ'] = 'ا',
                ['آ'] = 'ا',
                ['ٱ'] = 'ا',
                ['ؤ'] = 'و'
            };
        }

        private static IReadOnlyList<(string OldValue, string NewValue)> BuildSqlReplacements()
        {
            var steps = new List<(string OldValue, string NewValue)>();

            foreach (var pair in DigitMap)
                steps.Add((pair.Key.ToString(), pair.Value.ToString()));

            foreach (var pair in LetterMap)
                steps.Add((pair.Key.ToString(), pair.Value.ToString()));

            foreach (char removed in RemovedCharacters.Distinct())
                steps.Add((removed.ToString(), string.Empty));

            return steps;
        }

        public static bool IsDigitChar(char c) => DigitMap.ContainsKey(c) || (c >= '0' && c <= '9');

        public static bool IsPersianLetterChar(char c)
        {
            char normalized = NormalizeLetterChar(c);
            return PlateLetterSet.Contains(normalized);
        }

        public static bool IsSeparatorChar(char c) =>
            c == '|' || c == '-' || c == '/' || c == '\\' || c == '_' ||
            c == '.' || c == ',' || c == '،' || c == ';' || c == '؛' ||
            c == ':' || char.IsWhiteSpace(c);

        public static char NormalizeLetterChar(char c) =>
            LetterMap.TryGetValue(c, out char mapped) ? mapped : c;

        public static string NormalizeLetters(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var chars = input.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                chars[i] = NormalizeLetterChar(chars[i]);
            return new string(chars);
        }

        public static string NormalizeToEnglishDigits(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var chars = input.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (DigitMap.TryGetValue(chars[i], out char digit))
                    chars[i] = digit;
            }
            return new string(chars);
        }

        public static string ToPersianDigits(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var chars = input.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c >= '0' && c <= '9')
                    chars[i] = PersianDigits[c - '0'];
                else if (c >= '\u0660' && c <= '\u0669')
                    chars[i] = PersianDigits[c - '\u0660'];
                else if (c >= '\u06F0' && c <= '\u06F9')
                    chars[i] = PersianDigits[c - '\u06F0'];
            }
            return new string(chars);
        }

        public static string ExtractPersianDigits(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (DigitMap.TryGetValue(c, out char ascii))
                    sb.Append(PersianDigits[ascii - '0']);
                else if (c >= '0' && c <= '9')
                    sb.Append(PersianDigits[c - '0']);
            }
            return sb.ToString();
        }

        public static string ExtractPersianLetters(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                char normalized = NormalizeLetterChar(c);
                if (PlateLetterSet.Contains(normalized))
                    sb.Append(normalized);
            }
            return sb.ToString();
        }

        public static bool TryMapInputDigit(char input, out char persianDigit)
        {
            if (input >= '0' && input <= '9')
            {
                persianDigit = PersianDigits[input - '0'];
                return true;
            }
            if (input >= '\u06F0' && input <= '\u06F9')
            {
                persianDigit = input;
                return true;
            }
            if (input >= '\u0660' && input <= '\u0669')
            {
                persianDigit = PersianDigits[input - '\u0660'];
                return true;
            }

            persianDigit = '\0';
            return false;
        }

        public static bool TryMapInputLetter(char input, out char persianLetter)
        {
            char normalized = NormalizeLetterChar(input);
            if (PlateLetterSet.Contains(normalized))
            {
                persianLetter = normalized;
                return true;
            }

            persianLetter = '\0';
            return false;
        }

        /// <summary>
        /// Canonical comparison key: ASCII digits, canonical Persian letters,
        /// invisible/separator/whitespace characters removed, lower-cased and
        /// Latin "iran" mapped to "ایران". Meaningful letters and digits are
        /// preserved in their original order.
        /// </summary>
        public static string NormalizeForComparison(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (RemovedCharSet.Contains(c))
                    continue;

                char mapped = c;
                if (DigitMap.TryGetValue(c, out char asciiDigit))
                    mapped = asciiDigit;
                else if (LetterMap.TryGetValue(c, out char letter))
                    mapped = letter;

                if (char.IsLetterOrDigit(mapped))
                    sb.Append(mapped);
            }

            return sb.ToString().ToLowerInvariant().Replace("iran", IranLabel);
        }

        /// <summary>Backwards-compatible alias for the comparison normalizer.</summary>
        public static string NormalizePlate(string? input) => NormalizeForComparison(input);

        /// <summary>
        /// Search matching: empty/whitespace search matches everything; otherwise
        /// the normalized stored plate must contain the normalized search sequence.
        /// This supports full, partial, per-section and separator-free queries.
        /// </summary>
        public static bool Matches(string? storedPlate, string? searchInput)
        {
            string term = NormalizeForComparison(searchInput);
            if (term.Length == 0)
                return true;

            string normalizedPlate = NormalizeForComparison(storedPlate);
            return normalizedPlate.Contains(term, StringComparison.Ordinal);
        }

        public static string FormatDisplay(string? part1, string? part2, string? letter, string? part3)
        {
            return FormatDisplay(new PlateSections(
                NormalizeToEnglishDigits(part1),
                NormalizeToEnglishDigits(part2),
                NormalizeLetters(letter),
                NormalizeToEnglishDigits(part3)));
        }

        public static string FormatDisplay(PlateSections sections)
        {
            string p1 = ToPersianDigits(sections.Part1);
            string p2 = ToPersianDigits(sections.Part2);
            string letter = NormalizeLetters(sections.Letter);
            string p3 = ToPersianDigits(sections.Part3);

            if (string.IsNullOrEmpty(p1) && string.IsNullOrEmpty(p2) &&
                string.IsNullOrEmpty(letter) && string.IsNullOrEmpty(p3))
            {
                return string.Empty;
            }

            var parts = new List<string>(5);
            if (!string.IsNullOrEmpty(p1))
                parts.Add(p1);

            // Keep the country section when a leading part exists with any
            // following section; partial searches from one section stay clean.
            if (!string.IsNullOrEmpty(p1) &&
                (!string.IsNullOrEmpty(p2) || !string.IsNullOrEmpty(letter) || !string.IsNullOrEmpty(p3)))
            {
                parts.Add(IranLabel);
            }

            if (!string.IsNullOrEmpty(p2))
                parts.Add(p2);
            if (!string.IsNullOrEmpty(letter))
                parts.Add(letter);
            if (!string.IsNullOrEmpty(p3))
                parts.Add(p3);

            return string.Join(DisplaySeparator, parts);
        }

        public static string FormatDisplay(string? rawInput)
        {
            return TryParsePlate(rawInput, out PlateSections sections)
                ? FormatDisplay(sections)
                : string.Empty;
        }

        /// <summary>
        /// Parses standard formatted, spaced, separator-separated, or compact
        /// Iranian plates into their logical sections. Partial inputs are also
        /// placed into the most likely sections so they remain searchable.
        /// </summary>
        public static bool TryParsePlate(string? input, out PlateSections sections)
        {
            sections = new PlateSections(string.Empty, string.Empty, string.Empty, string.Empty);
            if (string.IsNullOrWhiteSpace(input))
                return false;

            string cleaned = CleanForParsing(input);
            if (cleaned.Length == 0)
                return false;

            int iranIndex = cleaned.IndexOf(IranLabel, StringComparison.Ordinal);
            if (iranIndex >= 0)
            {
                string left = RemoveWhitespace(cleaned[..iranIndex]);
                string right = RemoveWhitespace(cleaned[(iranIndex + IranLabel.Length)..]);

                string part1 = TakeDigits(left);
                ParseCompactTail(right, out string part2, out string letter, out string part3);
                sections = new PlateSections(part1, part2, letter, part3);
                return !sections.IsEmpty;
            }

            string[] tokens = cleaned
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (tokens.Length == 4 &&
                IsAllDigits(tokens[0]) && IsAllDigits(tokens[1]) &&
                IsAllLetters(tokens[2]) && IsAllDigits(tokens[3]))
            {
                sections = new PlateSections(
                    NormalizeToEnglishDigits(tokens[0]),
                    NormalizeToEnglishDigits(tokens[1]),
                    NormalizeLetters(tokens[2]),
                    NormalizeToEnglishDigits(tokens[3]));
                return true;
            }

            if (tokens.Length >= 2)
            {
                if (TryParseTokenList(tokens, out sections))
                    return true;
            }

            if (tokens.Length == 1)
            {
                string token = tokens[0];
                if (IsAllDigits(token))
                {
                    string digits = NormalizeToEnglishDigits(token);
                    if (digits.Length == 3)
                        sections = new PlateSections(string.Empty, digits, string.Empty, string.Empty);
                    else if (digits.Length == 5)
                        sections = new PlateSections(digits[..2], digits[2..], string.Empty, string.Empty);
                    else
                        sections = new PlateSections(digits, string.Empty, string.Empty, string.Empty);
                    return true;
                }

                if (IsAllLetters(token))
                {
                    sections = new PlateSections(string.Empty, string.Empty, NormalizeLetters(token), string.Empty);
                    return true;
                }

                string compact = RemoveWhitespace(token);
                ParseCompactPlate(compact, out sections);
                return !sections.IsEmpty;
            }

            return false;
        }

        private static bool TryParseTokenList(string[] tokens, out PlateSections sections)
        {
            sections = new PlateSections(string.Empty, string.Empty, string.Empty, string.Empty);

            if (tokens.Length == 3)
            {
                string t0 = tokens[0], t1 = tokens[1], t2 = tokens[2];
                if (IsAllDigits(t0) && IsAllLetters(t1) && IsAllDigits(t2))
                {
                    string d0 = NormalizeToEnglishDigits(t0);
                    if (d0.Length == 3)
                        sections = new PlateSections(string.Empty, d0, NormalizeLetters(t1), NormalizeToEnglishDigits(t2));
                    else
                        sections = new PlateSections(d0, string.Empty, NormalizeLetters(t1), NormalizeToEnglishDigits(t2));
                    return true;
                }
                if (IsAllDigits(t0) && IsAllDigits(t1) && IsAllLetters(t2))
                {
                    sections = new PlateSections(
                        NormalizeToEnglishDigits(t0),
                        NormalizeToEnglishDigits(t1),
                        NormalizeLetters(t2),
                        string.Empty);
                    return true;
                }
            }

            if (tokens.Length == 2)
            {
                string t0 = tokens[0], t1 = tokens[1];
                if (IsAllDigits(t0) && IsAllLetters(t1))
                {
                    string d0 = NormalizeToEnglishDigits(t0);
                    if (d0.Length == 3)
                        sections = new PlateSections(string.Empty, d0, NormalizeLetters(t1), string.Empty);
                    else
                        sections = new PlateSections(d0, string.Empty, NormalizeLetters(t1), string.Empty);
                    return true;
                }
                if (IsAllLetters(t0) && IsAllDigits(t1))
                {
                    sections = new PlateSections(
                        string.Empty,
                        string.Empty,
                        NormalizeLetters(t0),
                        NormalizeToEnglishDigits(t1));
                    return true;
                }
                if (IsAllDigits(t0) && IsAllDigits(t1))
                {
                    string d0 = NormalizeToEnglishDigits(t0);
                    string d1 = NormalizeToEnglishDigits(t1);
                    if (d0.Length == 3 && d1.Length == 2)
                        sections = new PlateSections(string.Empty, d0, string.Empty, d1);
                    else
                        sections = new PlateSections(d0, d1, string.Empty, string.Empty);
                    return true;
                }
            }

            return false;
        }

        private static string CleanForParsing(string input)
        {
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (RemovedCharSet.Contains(c))
                {
                    // Keep explicit separators/whitespace as a single space so
                    // token boundaries survive parsing.
                    if (char.IsWhiteSpace(c) || IsSeparatorChar(c))
                    {
                        if (sb.Length > 0 && sb[^1] != ' ')
                            sb.Append(' ');
                    }
                    continue;
                }

                char mapped = NormalizeLetterChar(c);
                if (DigitMap.TryGetValue(mapped, out char ascii))
                    mapped = ascii;
                sb.Append(mapped);
            }

            string result = sb.ToString().Trim();
            if (result.Length == 0)
                return string.Empty;

            return result
                .Replace("IRAN", IranLabel, StringComparison.OrdinalIgnoreCase)
                .Replace("  ", " ")
                .Trim();
        }

        private static void ParseCompactPlate(string compact, out PlateSections sections)
        {
            sections = new PlateSections(string.Empty, string.Empty, string.Empty, string.Empty);
            if (compact.Length == 0)
                return;

            int i = 0;
            while (i < compact.Length && IsAsciiDigit(compact[i])) i++;
            string leading = compact[..i];

            int letterStart = i;
            while (i < compact.Length && IsPersianLetterChar(compact[i])) i++;
            string letter = NormalizeLetters(compact[letterStart..i]);

            int trailingStart = i;
            while (i < compact.Length && IsAsciiDigit(compact[i])) i++;
            string trailing = compact[trailingStart..i];

            string part1 = string.Empty;
            string part2 = string.Empty;
            string part3 = trailing;

            if (leading.Length == 5 && letter.Length > 0)
            {
                part1 = leading[..2];
                part2 = leading[2..];
            }
            else if (leading.Length == 3 && letter.Length > 0)
            {
                part2 = leading;
            }
            else if (leading.Length == 2 && letter.Length > 0)
            {
                part1 = leading;
            }
            else if (leading.Length > 0)
            {
                if (trailing.Length == 2 && leading.Length == 5)
                {
                    part1 = leading[..2];
                    part2 = leading[2..];
                }
                else if (leading.Length == 3)
                {
                    part2 = leading;
                }
                else
                {
                    part1 = leading;
                }
            }

            sections = new PlateSections(part1, part2, letter, part3);
        }

        private static void ParseCompactTail(string right, out string part2, out string letter, out string part3)
        {
            part2 = string.Empty;
            letter = string.Empty;
            part3 = string.Empty;
            if (right.Length == 0)
                return;

            int i = 0;
            while (i < right.Length && IsAsciiDigit(right[i])) i++;
            string leading = right[..i];

            int letterStart = i;
            while (i < right.Length && IsPersianLetterChar(right[i])) i++;
            letter = NormalizeLetters(right[letterStart..i]);

            int trailingStart = i;
            while (i < right.Length && IsAsciiDigit(right[i])) i++;
            string trailing = right[trailingStart..i];

            if (leading.Length == 5 && letter.Length == 0)
            {
                part2 = leading[..3];
                part3 = leading[3..];
            }
            else if (leading.Length > 3)
            {
                part2 = leading[..3];
                part3 = leading[3..];
            }
            else
            {
                part2 = leading;
                part3 = trailing;
            }
        }

        private static string RemoveWhitespace(string input) =>
            new(input.Where(c => !char.IsWhiteSpace(c)).ToArray());

        private static string TakeDigits(string input)
        {
            var sb = new StringBuilder();
            foreach (char c in input)
            {
                if (IsAsciiDigit(c))
                    sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

        private static bool IsAllDigits(string value) =>
            value.Length > 0 && value.All(IsAsciiDigit);

        private static bool IsAllLetters(string value) =>
            value.Length > 0 && value.All(IsPersianLetterChar);
    }
}
