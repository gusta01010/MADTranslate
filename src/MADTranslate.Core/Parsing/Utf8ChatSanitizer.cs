using System.Globalization;
using System.Text;

namespace MADTranslate.Core.Parsing;

/// <summary>
/// Sanitizes translated outbound chat text, optionally normalizes characters unsupported by
/// FFXIV's built-in bitmap font, and enforces FFXIV's 500-byte UTF-8 chat box limit
/// without splitting multi-byte UTF-8 characters.
/// </summary>
public static class Utf8ChatSanitizer
{
    public const int MaxChatBytes = 500;

    /// <summary>
    /// Cleans control characters/newlines, optionally normalizes FFXIV-unsupported glyphs,
    /// and safely combines prefix + body within the UTF-8 byte ceiling.
    /// </summary>
    public static string SanitizeAndCombine(
        string prefix,
        string body,
        int maxBytes = MaxChatBytes,
        bool normalizeForFfxivFont = false)
    {
        if (maxBytes <= 0)
        {
            return string.Empty;
        }

        var cleanPrefix = SanitizeSingleLine(prefix, trim: false);
        var cleanBody = SanitizeSingleLine(body, trim: true);
        if (normalizeForFfxivFont)
        {
            cleanBody = NormalizeForFfxivFont(cleanBody);
        }

        var prefixBytes = Encoding.UTF8.GetByteCount(cleanPrefix);
        if (prefixBytes >= maxBytes)
        {
            return TruncateUtf8(cleanPrefix, maxBytes);
        }

        var remainingBytes = maxBytes - prefixBytes;
        var truncatedBody = TruncateUtf8(cleanBody, remainingBytes);
        return $"{cleanPrefix}{truncatedBody}";
    }

    /// <summary>
    /// Splits a message cleanly across multiple chat entries so each chunk fits within <paramref name="maxBytes"/>
    /// (preserving <paramref name="prefix"/> on every chunk). Prefers word boundaries before falling back to UTF-8 rune splits.
    /// </summary>
    public static IReadOnlyList<string> SplitForChat(
        string prefix,
        string body,
        int maxBytes = MaxChatBytes,
        bool normalizeForFfxivFont = false)
    {
        if (maxBytes <= 0)
        {
            return Array.Empty<string>();
        }

        var cleanPrefix = SanitizeSingleLine(prefix, trim: false);
        var cleanBody = SanitizeSingleLine(body, trim: true);
        if (normalizeForFfxivFont)
        {
            cleanBody = NormalizeForFfxivFont(cleanBody);
        }

        if (string.IsNullOrEmpty(cleanBody))
        {
            return Array.Empty<string>();
        }

        var prefixBytes = Encoding.UTF8.GetByteCount(cleanPrefix);
        if (prefixBytes >= maxBytes)
        {
            return [TruncateUtf8(cleanPrefix, maxBytes)];
        }

        var maxBodyBytes = maxBytes - prefixBytes;
        if (Encoding.UTF8.GetByteCount(cleanBody) <= maxBodyBytes)
        {
            return [$"{cleanPrefix}{cleanBody}"];
        }

        var chunks = new List<string>();
        var remaining = cleanBody.AsMemory();

        while (!remaining.IsEmpty)
        {
            var span = remaining.Span.TrimStart();
            if (span.IsEmpty)
            {
                break;
            }

            remaining = remaining[^span.Length..];

            var currentStr = remaining.ToString();
            if (Encoding.UTF8.GetByteCount(currentStr) <= maxBodyBytes)
            {
                chunks.Add($"{cleanPrefix}{currentStr}");
                break;
            }

            var candidate = TruncateUtf8(currentStr, maxBodyBytes);
            var splitIdx = candidate.LastIndexOf(' ');

            if (splitIdx > 0)
            {
                chunks.Add($"{cleanPrefix}{candidate[..splitIdx].TrimEnd()}");
                remaining = remaining[(splitIdx + 1)..];
            }
            else
            {
                chunks.Add($"{cleanPrefix}{candidate}");
                remaining = remaining[candidate.Length..];
            }
        }

        return chunks;
    }

    /// <summary>
    /// Normalizes text so characters missing from FFXIV's default AXIS font (such as Latin Extended-A/B
    /// diacritics like Esperanto ĉ/ĵ, Polish ł, Turkish ş/ğ/ı, combining marks, smart quotes, color emojis,
    /// zero-width format characters, and unassigned PUA glyphs outside U+E020–U+E0E9) are normalized or removed
    /// while preserving Latin-1 (PT/ES/FR/DE), CJK/Japanese, and active FFXIV icons.
    /// </summary>
    public static string NormalizeForFfxivFont(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        // First compose any decomposed combining sequences (e.g., 'e' + combining acute -> 'é' U+00E9)
        var composed = input.Normalize(NormalizationForm.FormC);
        var sb = new StringBuilder(composed.Length);

        foreach (var rune in composed.EnumerateRunes())
        {
            var value = rune.Value;

            // Strip zero-width format characters, emoji variation selectors, color emojis (U+1F000–U+1FAFF),
            // and unassigned PUA codepoints outside FFXIV's active icon range (U+E020–U+E0E9).
            if (IsZeroWidthFormatRune(value) ||
                value is 0xFE0E or 0xFE0F ||
                value is >= 0x1F000 and <= 0x1FAFF ||
                value is (>= 0xE000 and <= 0xE01F) or (>= 0xE0F0 and <= 0xF8FF))
            {
                continue;
            }

            if (!rune.IsBmp)
            {
                sb.Append(rune.ToString());
                continue;
            }

            var ch = (char)value;
            switch (ch)
            {
                case '\u201C' or '\u201D' or '\u201E' or '\u201F':
                    sb.Append('"');
                    continue;
                case '\u2018' or '\u2019' or '\u201A' or '\u201B':
                    sb.Append('\'');
                    continue;
                case '\u2013' or '\u2014' or '\u2015' or '\u2212':
                    sb.Append('-');
                    continue;
                case '\u2026':
                    sb.Append("...");
                    continue;
                case '\u00A0' or '\u202F' or '\u2007':
                    sb.Append(' ');
                    continue;
                case 'Ł':
                    sb.Append('L');
                    continue;
                case 'ł':
                    sb.Append('l');
                    continue;
                case 'Đ':
                    sb.Append('D');
                    continue;
                case 'đ':
                    sb.Append('d');
                    continue;
                case 'Œ':
                    sb.Append("OE");
                    continue;
                case 'œ':
                    sb.Append("oe");
                    continue;
                case 'ı':
                    sb.Append('i');
                    continue;
                case 'İ':
                    sb.Append('I');
                    continue;
                case 'Ħ':
                    sb.Append('H');
                    continue;
                case 'ħ':
                    sb.Append('h');
                    continue;
                case 'Ŧ':
                    sb.Append('T');
                    continue;
                case 'ŧ':
                    sb.Append('t');
                    continue;
                case 'Ŋ':
                    sb.Append('N');
                    continue;
                case 'ŋ':
                    sb.Append('n');
                    continue;
            }

            // Latin Extended-A/B (U+0100..U+024F) and Latin Extended Additional (U+1E00..U+1EFF):
            // Strip combining diacritics since FFXIV's default font renders them as missing-glyph '='.
            if (ch is (>= '\u0100' and <= '\u024F') or (>= '\u1E00' and <= '\u1EFF'))
            {
                var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
                foreach (var dc in decomposed)
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(dc) != UnicodeCategory.NonSpacingMark)
                    {
                        sb.Append(dc);
                    }
                }
                continue;
            }

            // Drop any stray standalone combining marks that would render as missing-glyph '='
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(ch);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Strips null bytes and collapses CR/LF/control characters into single spaces.
    /// </summary>
    public static string SanitizeSingleLine(string? input, bool trim = true)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        var previousWasSpace = false;

        foreach (var ch in input)
        {
            if (ch == '\0')
            {
                continue;
            }

            if (ch is '\r' or '\n' or '\t')
            {
                if (!previousWasSpace)
                {
                    sb.Append(' ');
                    previousWasSpace = true;
                }
                continue;
            }

            if (char.IsControl(ch) || IsZeroWidthFormatRune(ch))
            {
                continue;
            }

            sb.Append(ch);
            previousWasSpace = ch == ' ';
        }

        var result = sb.ToString();
        return trim ? result.Trim() : result;
    }

    private static bool IsZeroWidthFormatRune(int value) => value is
        0x200B or // Zero Width Space
        0x200C or // Zero Width Non-Joiner
        0x200D or // Zero Width Joiner
        0x200E or // Left-to-Right Mark
        0x200F or // Right-to-Left Mark
        0x2060 or // Word Joiner
        0xFEFF;   // Zero Width No-Break Space / BOM

    /// <summary>
    /// Truncates a string so its UTF-8 encoding does not exceed maxBytes, preserving valid Unicode scalar values.
    /// </summary>
    public static string TruncateUtf8(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text) || maxBytes <= 0)
        {
            return string.Empty;
        }

        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var sb = new StringBuilder();
        var usedBytes = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            var runeBytes = rune.Utf8SequenceLength;
            if (usedBytes + runeBytes > maxBytes)
            {
                break;
            }

            sb.Append(rune.ToString());
            usedBytes += runeBytes;
        }

        return sb.ToString();
    }
}
