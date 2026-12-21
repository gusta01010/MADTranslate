using System.Text;

namespace TcheTranslate.Core.Context;

/// <summary>
/// Builds concise, deterministic FFXIV-aware system prompts and framed user messages
/// for reliable LLM chat translation across small, fast, and reasoning models.
/// </summary>
public sealed class GlossaryPromptBuilder
{
    public string BuildSystemPrompt(
        string sourceLanguage,
        string targetLanguage,
        IReadOnlyDictionary<string, string>? glossary = null,
        string? customInstructions = null)
    {
        var target = targetLanguage.Trim();
        var sb = new StringBuilder();

        var sourceClause = string.IsNullOrWhiteSpace(sourceLanguage) ||
                           sourceLanguage.Equals("Auto", StringComparison.OrdinalIgnoreCase)
            ? "from whatever language the player writes"
            : $"from {sourceLanguage.Trim()}";

        sb.AppendLine($"You are a real-time Final Fantasy XIV (FFXIV) in-game chat translator translating {sourceClause} into {target}.");
        sb.AppendLine("Rules:");
        sb.AppendLine($"- ALWAYS translate the input text into {target}. Do NOT repeat or echo the source text unchanged unless it is genuinely already written in {target}.");
        sb.AppendLine("- Translate informal chat, missing accents (e.g., \"nao\" = \"não\"), typos, slang, and elongated words (e.g., \"issoooo\", \"plsss\") naturally into " + target + ".");
        sb.AppendLine("- Output ONLY the translated chat message. Do not add quotes, delimiters, explanations, notes, or prefixes.");
        sb.AppendLine("- Match the original capitalization and energy (keep ALL-CAPS emphatic, keep casual lowercase lowercase, do not add unnecessary periods).");
        sb.AppendLine("- Preserve all placeholder tokens like ⟦0⟧, ⟦1⟧, etc. verbatim in their natural position.");
        sb.AppendLine("- Preserve player names, emoticons (o/, :D, :d, >.<, o.o, ^^), and standard FFXIV abbreviations (TB, PF, LB3, MT, OT, gg, tyfp) verbatim.");
        sb.AppendLine("- Output a single line with no line breaks.");

        if (glossary is { Count: > 0 })
        {
            sb.AppendLine("Preferred FFXIV glossary mappings:");
            foreach (var (term, translation) in glossary)
            {
                if (!string.IsNullOrWhiteSpace(term) && !string.IsNullOrWhiteSpace(translation))
                {
                    sb.AppendLine($"- \"{term.Trim()}\" -> \"{translation.Trim()}\"");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(customInstructions))
        {
            sb.AppendLine("Additional instructions:");
            sb.AppendLine(customInstructions.Trim());
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Wraps the raw chat text with an explicit translation directive so fast/distilled
    /// models do not echo the input back unchanged.
    /// </summary>
    public string BuildUserPrompt(string text, string targetLanguage)
    {
        return $"Translate the following FFXIV chat message into {targetLanguage.Trim()} (output ONLY the translation):\n<<<{text}>>>";
    }
}
