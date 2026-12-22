using System.Text.RegularExpressions;

namespace MADTranslate.Core.Tokens;

public sealed record MaskedToken(int Index, string Placeholder, string OriginalValue);

public sealed record TextMacroMaskResult(
    string MaskedText,
    IReadOnlyList<MaskedToken> Tokens,
    bool HasTranslatableText);

/// <summary>
/// Masks FFXIV chat text macros (&lt;t&gt;, &lt;pos&gt;, &lt;flag&gt;, &lt;se.1&gt;, &lt;1&gt;-&lt;8&gt;, etc.)
/// and standalone emoticons/kaomoji (:&gt;, :D, :3, o/, &gt;.&lt;, etc.)
/// into neutral placeholders (⟦0⟧, ⟦1⟧, ...) so LLMs preserve them verbatim.
/// </summary>
public sealed partial class TextMacroMasker
{
    public TextMacroMaskResult Mask(string input, int startIndex = 0, bool maskEmoticons = true)
    {
        if (string.IsNullOrEmpty(input))
        {
            return new TextMacroMaskResult(string.Empty, Array.Empty<MaskedToken>(), false);
        }

        var tokens = new List<MaskedToken>();
        var nextIndex = startIndex;

        var masked = FfxivMacroRegex().Replace(input, match =>
        {
            var idx = nextIndex++;
            var placeholder = FormatPlaceholder(idx);
            tokens.Add(new MaskedToken(idx, placeholder, match.Value));
            return placeholder;
        });

        if (maskEmoticons)
        {
            masked = EmoticonRegex().Replace(masked, match =>
            {
                var idx = nextIndex++;
                var placeholder = FormatPlaceholder(idx);
                tokens.Add(new MaskedToken(idx, placeholder, match.Value));
                return placeholder;
            });
        }

        var hasTranslatableText = HasTextOutsidePlaceholders(masked);
        return new TextMacroMaskResult(masked, tokens, hasTranslatableText);
    }

    public string Restore(string translatedText, IReadOnlyList<MaskedToken> tokens)
    {
        if (tokens.Count == 0)
        {
            return translatedText;
        }

        var result = translatedText ?? string.Empty;
        var missing = new List<string>();

        foreach (var token in tokens)
        {
            var pattern = new Regex($@"⟦\s*{token.Index}\s*⟧", RegexOptions.CultureInvariant);
            if (pattern.IsMatch(result))
            {
                result = pattern.Replace(result, _ => token.OriginalValue);
            }
            else
            {
                missing.Add(token.OriginalValue);
            }
        }

        if (missing.Count > 0)
        {
            var suffix = string.Join(' ', missing);
            result = string.IsNullOrWhiteSpace(result) ? suffix : $"{result.TrimEnd()} {suffix}";
        }

        return result;
    }

    public static string FormatPlaceholder(int index) => $"⟦{index}⟧";

    public static bool HasTextOutsidePlaceholders(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var stripped = AnyPlaceholderRegex().Replace(text, string.Empty);
        return !string.IsNullOrWhiteSpace(stripped);
    }

    [GeneratedRegex(
        @"<(?:t|target|tt|t2t|f|focus|mo|mouse|me|lt|lasttarget|le|lastenemy|la|lastattacker|pos|flag|item|quest|status|pf|map|job|hp|hpp|mp|mpp|tp|thp|thpp|tmp|tmpp|fhp|fhpp|lthp|lthpp|time|etime|square|circle|cross|triangle|[1-8]|p[1-8]|se\.(?:1[0-6]|[1-9])|attack[1-8]|bind[1-3]|ignore[1-2]|recast\.[^<>]+)>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FfxivMacroRegex();

    [GeneratedRegex(
        @"(?<=^|[\s(])(?:\\o/|\\o|o/|o7|</3|<3|:'\(|:'\)|:'>|:\^?\)|:\^?\(|:\)|:\(|:>|:<|:D|:d|:P|:p|:O|:o|:3|:v|:V|:c|:C|:s|:S|:/|:\\|:\||;\)|;\(|;>|;<|;D|;d|;P|;p|;3|=\)|=\(|=>|=<|=D|=d|=3|xD|XD|>\.<|<\.>|<\.<|>\.>|>_>|<_<|o\.o|O\.O|o_o|O_O|0_0|\^+\^+|\^\.\^|[uU]w[uU]|[oO]w[oO]|[uU]\.[uU]|[tT]_[tT]|[tT]\.[tT]|-_-|\._\.|;_;|\$_\$)(?=$|[\s.,!?)\]])",
        RegexOptions.CultureInvariant)]
    private static partial Regex EmoticonRegex();

    [GeneratedRegex(@"⟦\s*\d+\s*⟧", RegexOptions.CultureInvariant)]
    private static partial Regex AnyPlaceholderRegex();
}
