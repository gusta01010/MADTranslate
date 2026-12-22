using System.Text;
using MADTranslate.Core.Models;

namespace MADTranslate.Core.Context;

/// <summary>
/// Builds concise, deterministic FFXIV-aware system prompts and framed user messages
/// for Translate, GrammarFix (faithful proofreading, ignores style presets),
/// and Enhance (same-language rewrite/polish with strict input-language lock).
/// </summary>
public sealed class GlossaryPromptBuilder
{
    public string BuildSystemPrompt(
        string sourceLanguage,
        string targetLanguage,
        IReadOnlyDictionary<string, string>? glossary = null,
        string? customInstructions = null,
        ProcessingMode mode = ProcessingMode.Translate,
        string? styleInstructions = null)
    {
        var sb = new StringBuilder();
        var applyStyle = mode != ProcessingMode.GrammarFix && !string.IsNullOrWhiteSpace(styleInstructions);
        var hasExplicitSource = !string.IsNullOrWhiteSpace(sourceLanguage) &&
                                !sourceLanguage.Equals("Auto", StringComparison.OrdinalIgnoreCase);

        switch (mode)
        {
            case ProcessingMode.GrammarFix:
                sb.AppendLine("You are a real-time Final Fantasy XIV (FFXIV) in-game chat proofreader and grammar corrector.");
                sb.AppendLine("Rules:");
                sb.AppendLine("- ALWAYS rewrite the message into natural, fluent, grammatically correct phrasing in the SAME language as the input. Do NOT translate to another language.");
                sb.AppendLine("- Fix ALL spelling mistakes and transposed typos (e.g., \"ohw\" -> \"how\"), missing accents (e.g., \"voce\" -> \"você\", \"nao\" -> \"não\"), wrong verb forms, missing prepositions, punctuation, and unnatural or scrambled word order.");
                sb.AppendLine("- Do NOT leave broken word order untouched as \"intentional style\" — fix it so a native speaker would say it naturally.");
                sb.AppendLine("- Do NOT rewrite into a different persona or add extra fluff; stay faithful to the player's original meaning and words.");
                sb.AppendLine("- Only return the input unchanged if it is already completely natural and error-free.");
                sb.AppendLine("- Output ONLY the corrected chat message. Do not add quotes, delimiters, explanations, notes, or prefixes.");
                sb.AppendLine("- Match the original capitalization and energy (keep ALL-CAPS emphatic, keep casual lowercase lowercase, do not add unnecessary periods).");
                sb.AppendLine("- Keep intentional expressive elongations and interjections unchanged (e.g., \"ebaaa\", \"oiii\", \"noooo\", \"yayyy\"); do NOT shorten them.");
                sb.AppendLine("- Preserve all placeholder tokens like ⟦0⟧, ⟦1⟧, etc. verbatim in their natural position.");
                sb.AppendLine("- Preserve player names, standard FFXIV abbreviations (TB, PF, LB3, MT, OT, gg, tyfp), and ALL emoticons/kaomoji character-for-character (e.g., :>, :3, :D, :d, o/, >.<, o.o, ^^, T_T) — NEVER replace one emoticon with another.");
                sb.AppendLine("- Output a single line with no line breaks.");
                sb.AppendLine("Examples:");
                sb.AppendLine("- Input: <<<ohw are you>>> -> Output: how are you");
                sb.AppendLine("- Input: <<<drive a car you would?>>> -> Output: would you drive a car?");
                sb.AppendLine("- Input: <<<voce pedir carona gostaria?>>> -> Output: você gostaria de pedir carona?");
                sb.AppendLine("- Input: <<<ebaaa :> legal>>> -> Output: ebaaa :> legal");
                break;

            case ProcessingMode.Enhance:
                sb.AppendLine("You are a real-time Final Fantasy XIV (FFXIV) in-game chat writer and style editor.");
                sb.AppendLine("Rules:");
                sb.AppendLine("- CRITICAL: Your output MUST be written in the EXACT same language as the input text inside <<<...>>>.");
                sb.AppendLine("- Even though these instructions, the style preset, or chat history may be written in English, NEVER translate the input to English (Portuguese -> Portuguese, Japanese -> Japanese, Spanish -> Spanish, English -> English).");
                if (hasExplicitSource)
                {
                    sb.AppendLine($"- The output language is strictly {sourceLanguage.Trim()}.");
                }
                sb.AppendLine("- Fix any spelling, accent, grammar, or word-order errors, and express the player's exact intent more clearly or in the requested writing style/persona.");
                sb.AppendLine("- Keep it concise and natural for in-game chat. Do NOT invent new facts, excuses, or details the player did not mean.");
                sb.AppendLine("- Rewrite ONLY the new message inside <<<...>>>. Do NOT prepend greetings, salutations, catchphrases, or sentences from previous messages unless the input itself contains them.");
                sb.AppendLine("- Output ONLY the enhanced chat message. Do not add quotes, delimiters, explanations, notes, or prefixes.");
                sb.AppendLine("- Preserve all placeholder tokens like ⟦0⟧, ⟦1⟧, etc. verbatim in their natural position.");
                sb.AppendLine("- Preserve player names, standard FFXIV abbreviations (TB, PF, LB3, MT, OT, gg, tyfp), and ALL emoticons/kaomoji character-for-character (e.g., :>, :3, :D, :d, o/, >.<, o.o, ^^, T_T) — NEVER replace one emoticon with another.");
                sb.AppendLine("- Output a single line with no line breaks.");
                sb.AppendLine("Examples (notice the output ALWAYS stays in the input's language):");
                sb.AppendLine("- Style: polite | Input: <<<bora logo que to sem tempo>>> -> Output: Vamos logo, por favor, estou com pouco tempo.");
                sb.AppendLine("- Style: archaic RP | Input: <<<vamos ajudar aquele grupo>>> -> Output: Vamos, pois, prestar auxílio àquele grupo.");
                sb.AppendLine("- Style: raid callout | Input: <<<everyone please stack in the middle right now>>> -> Output: Stack mid now!");
                break;

            default:
                var target = targetLanguage.Trim();
                var sourceClause = hasExplicitSource
                    ? $"from {sourceLanguage.Trim()}"
                    : "from whatever language the player writes";

                sb.AppendLine($"You are a real-time Final Fantasy XIV (FFXIV) in-game chat translator translating {sourceClause} into {target}.");
                sb.AppendLine("Rules:");
                sb.AppendLine($"- ALWAYS translate the input text into {target}. Do NOT repeat or echo the source text unchanged unless it is genuinely already written in {target}.");
                sb.AppendLine($"- Translate informal chat, missing accents (e.g., \"nao\" = \"não\"), typos, slang, and elongated words (e.g., \"issoooo\", \"plsss\") naturally into {target}.");
                sb.AppendLine("- Output ONLY the translated chat message. Do not add quotes, delimiters, explanations, notes, or prefixes.");
                sb.AppendLine("- Match the original capitalization and energy (keep ALL-CAPS emphatic, keep casual lowercase lowercase, do not add unnecessary periods).");
                sb.AppendLine("- Preserve all placeholder tokens like ⟦0⟧, ⟦1⟧, etc. verbatim in their natural position.");
                sb.AppendLine("- Preserve player names, standard FFXIV abbreviations (TB, PF, LB3, MT, OT, gg, tyfp), and ALL emoticons/kaomoji character-for-character (e.g., :>, :3, :D, :d, o/, >.<, o.o, ^^, T_T) — NEVER replace one emoticon with another.");
                sb.AppendLine("- Output a single line with no line breaks.");
                break;
        }

        if (applyStyle)
        {
            if (mode == ProcessingMode.Enhance)
            {
                sb.AppendLine("Writing style / persona (adapt this tone/style INTO the input's language; do NOT switch to English because these instructions are in English):");
            }
            else
            {
                sb.AppendLine("Writing style / persona (apply naturally while following all rules above):");
            }
            sb.AppendLine(styleInstructions!.Trim());
        }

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
    /// Wraps the raw chat text with an explicit directive so fast/distilled
    /// models do not echo or drift from the requested mode or language.
    /// </summary>
    public string BuildUserPrompt(
        string text,
        string targetLanguage,
        ProcessingMode mode = ProcessingMode.Translate,
        string? regenerationHint = null)
    {
        var basePrompt = mode switch
        {
            ProcessingMode.GrammarFix =>
                $"Correct the spelling, accents, grammar, and word order in the SAME language for this FFXIV chat message (output ONLY the corrected message):\n<<<{text}>>>",
            ProcessingMode.Enhance =>
                $"Rewrite and polish ONLY this new FFXIV chat message following the active style (do NOT repeat greetings, openings, or lines from prior messages). KEEP the EXACT SAME language as the text inside <<<...>>> (do NOT translate to English). Output ONLY the rewritten message:\n<<<{text}>>>",
            _ =>
                $"Translate the following FFXIV chat message into {targetLanguage.Trim()} (output ONLY the translation):\n<<<{text}>>>"
        };

        if (string.IsNullOrWhiteSpace(regenerationHint))
        {
            return basePrompt;
        }

        return $"{basePrompt}\nAdditional adjustment requested by the player: {regenerationHint.Trim()}";
    }
}
