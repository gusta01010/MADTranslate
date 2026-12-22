using System.Text;
using MADTranslate.Core.Models;

namespace MADTranslate.Core.Context;

/// <summary>
/// Builds concise, positive-framed FFXIV-aware system prompts and XML-delimited user messages
/// for Translate, GrammarFix (faithful proofreading, ignores style presets),
/// and Enhance (same-language style editing with zero hardcoded language priming).
/// </summary>
public sealed class GlossaryPromptBuilder
{
    public string BuildSystemPrompt(
        string sourceLanguage,
        string targetLanguage,
        IReadOnlyDictionary<string, string>? glossary = null,
        string? customInstructions = null,
        ProcessingMode mode = ProcessingMode.Translate,
        string? styleInstructions = null,
        PlayerGender speakerGender = PlayerGender.Unspecified)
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
                sb.AppendLine("- Identify the language of <input> and write your entire response strictly in that exact same language.");
                sb.AppendLine("- Fix spelling mistakes, transposed typos, missing diacritics/accents, verb forms, prepositions, punctuation, and unnatural or scrambled word order so it reads naturally to a native speaker.");
                sb.AppendLine("- Stay faithful to the player's original meaning, wording, capitalization, and energy (preserve ALL-CAPS emphasis, casual lowercase, and intentional expressive elongations).");
                sb.AppendLine("- Keep every placeholder token (⟦0⟧, ⟦1⟧, etc.), player name, and FFXIV term (TB, PF, LB3, MT, OT, gg, tyfp) verbatim.");
                sb.AppendLine("- Output only the corrected chat message as plain text on a single line, with no quotes, tags, or commentary.");
                break;

            case ProcessingMode.Enhance:
                sb.AppendLine("You are a real-time Final Fantasy XIV (FFXIV) in-game chat style editor.");
                sb.AppendLine("Rules:");
                sb.AppendLine("- Identify the language of <input> and write your entire response strictly in that exact same language.");
                if (hasExplicitSource)
                {
                    sb.AppendLine($"- Write exclusively in {sourceLanguage.Trim()}.");
                }
                sb.AppendLine("- Polish grammar, spelling, and phrasing while applying the requested writing style/persona.");
                sb.AppendLine("- Keep the player's core meaning and intent intact as a concise single chat line with actual words.");
                sb.AppendLine("- Rewrite only <input>; treat any <context> strictly as background for topic, names, and pronouns, ignoring the language or openings of <context>.");
                sb.AppendLine("- Keep every placeholder token (⟦0⟧, ⟦1⟧, etc.), player name, and FFXIV term (TB, PF, LB3, MT, OT, gg, tyfp) verbatim.");
                sb.AppendLine("- Output only the final chat message as plain text on a single line, with no quotes, tags, or commentary.");
                break;

            default:
                var target = targetLanguage.Trim();
                var sourceClause = hasExplicitSource
                    ? $"from {sourceLanguage.Trim()}"
                    : "from the language of <input>";

                sb.AppendLine($"You are a real-time Final Fantasy XIV (FFXIV) in-game chat translator translating {sourceClause} into {target}.");
                sb.AppendLine("Rules:");
                sb.AppendLine($"- Always produce a natural, idiomatic translation of <input> in {target}.");
                sb.AppendLine($"- Interpret casual chat, slang, typos, missing diacritics, and expressive elongations naturally into {target}.");
                sb.AppendLine("- Match the original capitalization, tone, and energy (preserve ALL-CAPS emphasis and casual lowercase).");
                sb.AppendLine("- Keep every placeholder token (⟦0⟧, ⟦1⟧, etc.), player name, and FFXIV term (TB, PF, LB3, MT, OT, gg, tyfp) verbatim.");
                sb.AppendLine($"- Output only the final {target} chat message as plain text on a single line, with no quotes, tags, or commentary.");
                break;
        }

        switch (speakerGender)
        {
            case PlayerGender.Male:
                sb.AppendLine("Speaker gender: Male. Use masculine grammatical agreement, adjectives, and first-person forms for the speaker whenever the output language marks gender.");
                break;
            case PlayerGender.Female:
                sb.AppendLine("Speaker gender: Female. Use feminine grammatical agreement, adjectives, and first-person forms for the speaker whenever the output language marks gender.");
                break;
            case PlayerGender.Neutral:
                sb.AppendLine("Speaker gender: Neutral / non-binary. Use gender-neutral phrasing for the speaker whenever the output language allows.");
                break;
        }

        if (applyStyle)
        {
            if (mode == ProcessingMode.Enhance)
            {
                sb.AppendLine("Writing style / persona (express only the tone/personality in the exact language of <input>; <input>'s language overrides any language or phrasing examples in this style):");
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
    /// Wraps the raw chat message in XML tags with a concise post-input recency anchor
    /// so fast/distilled models lock onto the input's exact language and task.
    /// </summary>
    public string BuildUserPrompt(
        string text,
        string targetLanguage,
        ProcessingMode mode = ProcessingMode.Translate,
        string? regenerationHint = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<input>");
        sb.AppendLine(text);
        sb.AppendLine("</input>");

        if (!string.IsNullOrWhiteSpace(regenerationHint))
        {
            sb.AppendLine($"Player adjustment: {regenerationHint.Trim()}");
        }

        var directive = mode switch
        {
            ProcessingMode.GrammarFix =>
                "Correct spelling, diacritics, grammar, and word order in <input>'s exact language. Output only the corrected single-line chat message.",
            ProcessingMode.Enhance =>
                "Rewrite <input> in its own exact language using the active style (ignoring any other language in <context> or the style), with fresh phrasing that avoids repeating catchphrases from <context>. Output only the single-line chat message.",
            _ =>
                $"Translate <input> naturally into {targetLanguage.Trim()}. Output only the single-line {targetLanguage.Trim()} message."
        };

        sb.Append(directive);
        return sb.ToString();
    }
}
