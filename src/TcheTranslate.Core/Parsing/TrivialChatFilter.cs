using System.Text.RegularExpressions;

namespace TcheTranslate.Core.Parsing;

/// <summary>
/// Detects trivial chat messages (universal MMO shorthand, emoticons, laughter, numbers, or punctuation)
/// that should pass through instantly in 0 ms without spending an LLM call.
/// </summary>
public static partial class TrivialChatFilter
{
    private static readonly HashSet<string> UniversalShorthand = new(StringComparer.OrdinalIgnoreCase)
    {
        "o/", "\\o", "\\o/", "o7",
        "gg", "gf", "gj", "gz", "gl", "hf", "glhf", "wp",
        "ty", "tyfp", "tyf", "tysm", "thx", "np", "yw", "wb",
        "ok", "okay", "k", "kk",
        "brb", "afk", "gtg", "rdy", "mb", "sry", "nw", "rn",
        "lol", "lmao", "lmfao", "rofl", "xd", "idk", "tbh", "imo",
        "hi", "hey", "yo", "sup", "bye", "cya", "gn", "gm",
        "y", "n", "yes", "no", "rip", "f", "w", "l"
    };

    public static bool IsTrivial(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return true;
        }

        var trimmed = input.Trim();

        // Single-token universal shorthand (e.g., "o/", "gg", "tyfp", "rdy")
        if (UniversalShorthand.Contains(trimmed))
        {
            return true;
        }

        // Laughter patterns (e.g., "kkkkk", "hahaha", "hehehe", "rsrsrs", "jajaja", "wwww")
        if (LaughterRegex().IsMatch(trimmed))
        {
            return true;
        }

        // Emoticons only (e.g., ":D", ":d", "o.o", ">.<", "^^", ";)", "T_T", ":3", "owo", "uwu")
        if (EmoticonRegex().IsMatch(trimmed))
        {
            return true;
        }

        // Numbers, whitespace, or punctuation only (e.g., "???", "!!!", "123", "...", "5")
        if (NoLettersRegex().IsMatch(trimmed))
        {
            return true;
        }

        return false;
    }

    [GeneratedRegex(
        @"^(?:k{2,}|w{2,}|(?:ha){2,}h?|(?:he){2,}h?|(?:hi){2,}h?|(?:ja){2,}j?|(?:rs){2,}r?|l+o+l+|x+d+)[!?.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LaughterRegex();

    [GeneratedRegex(
        @"^(?:o\.o|o_o|0_0|>.<|<.<|>.>|\^+\^+|uwu|owo|t_t|-_-|\._\.|;_;|:\)|:\(|:d|:p|:o|:3|;\)|;\(|=\)|=\(|<3|\s)+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmoticonRegex();

    [GeneratedRegex(@"^[\d\s\p{P}\p{S}]+$", RegexOptions.CultureInvariant)]
    private static partial Regex NoLettersRegex();
}
