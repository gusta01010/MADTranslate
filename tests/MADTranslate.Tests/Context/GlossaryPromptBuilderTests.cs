using MADTranslate.Core.Context;
using MADTranslate.Core.Models;
using Xunit;

namespace MADTranslate.Tests.Context;

public sealed class GlossaryPromptBuilderTests
{
    [Fact]
    public void BuildSystemPrompt_TranslateMode_IncludesPositiveFramingCasingStyleAndGlossary()
    {
        var builder = new GlossaryPromptBuilder();
        var prompt = builder.BuildSystemPrompt(
            sourceLanguage: "Auto",
            targetLanguage: "English",
            glossary: new Dictionary<string, string>
            {
                ["puxa tudo"] = "pull wall-to-wall",
                ["TB"] = "tankbuster"
            },
            customInstructions: "Keep a casual, friendly raid tone.",
            mode: ProcessingMode.Translate,
            styleInstructions: "Be concise and upbeat.");

        Assert.Contains("from the language of <input>", prompt);
        Assert.Contains("into English", prompt);
        Assert.Contains("natural, idiomatic translation of <input> in English", prompt);
        Assert.Contains("capitalization, tone, and energy", prompt);
        Assert.Contains("Be concise and upbeat.", prompt);
        Assert.Contains("\"puxa tudo\" -> \"pull wall-to-wall\"", prompt);
        Assert.Contains("\"TB\" -> \"tankbuster\"", prompt);
        Assert.Contains("Keep a casual, friendly raid tone.", prompt);
        Assert.Contains("⟦0⟧", prompt);
    }

    [Fact]
    public void BuildSystemPrompt_GrammarFixMode_IgnoresStylePresetAndHasNoLanguagePriming()
    {
        var builder = new GlossaryPromptBuilder();
        var prompt = builder.BuildSystemPrompt(
            sourceLanguage: "Auto",
            targetLanguage: "Japanese",
            mode: ProcessingMode.GrammarFix,
            styleInstructions: "Speak like a pirate captain!");

        Assert.Contains("proofreader and grammar corrector", prompt);
        Assert.Contains("exact same language", prompt);
        Assert.Contains("scrambled word order", prompt);
        Assert.Contains("expressive elongations", prompt);
        Assert.DoesNotContain("pirate captain", prompt);
        Assert.DoesNotContain("Portuguese", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("English", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Japanese", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Spanish", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildSystemPrompt_EnhanceMode_AppliesStyleAndContainsZeroHardcodedLanguages()
    {
        var builder = new GlossaryPromptBuilder();
        var prompt = builder.BuildSystemPrompt(
            sourceLanguage: "Auto",
            targetLanguage: "Japanese",
            mode: ProcessingMode.Enhance,
            styleInstructions: "Speak in refined archaic Eorzean prose.",
            speakerGender: PlayerGender.Male);

        Assert.Contains("style editor", prompt);
        Assert.Contains("exact same language", prompt);
        Assert.Contains("concise single chat line with actual words", prompt);
        Assert.Contains("ignoring the language or openings of <context>", prompt);
        Assert.Contains("<input>'s language overrides any language", prompt);
        Assert.Contains("Speak in refined archaic Eorzean prose.", prompt);
        Assert.Contains("Speaker gender: Male", prompt);

        // Zero hardcoded language names or Portuguese lexical priming
        Assert.DoesNotContain("Portuguese", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("English", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Spanish", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Japanese", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("obrigado", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bora", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("vamos", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildSystemPrompt_EnhanceMode_RespectsExplicitSourceLanguageWhenConfigured()
    {
        var builder = new GlossaryPromptBuilder();
        var prompt = builder.BuildSystemPrompt(
            sourceLanguage: "Portuguese (BR)",
            targetLanguage: "Japanese",
            mode: ProcessingMode.Enhance);

        Assert.Contains("Write exclusively in Portuguese (BR).", prompt);
        Assert.DoesNotContain("Japanese", prompt);
    }

    [Fact]
    public void BuildUserPrompt_FramesXmlInputWithPostInputRecencyAnchor()
    {
        var builder = new GlossaryPromptBuilder();

        var translatePrompt = builder.BuildUserPrompt("mas nao quero issoooo >.<", "Japanese", ProcessingMode.Translate);
        Assert.Contains("<input>", translatePrompt);
        Assert.Contains("mas nao quero issoooo >.<", translatePrompt);
        Assert.Contains("</input>", translatePrompt);
        Assert.EndsWith("Output only the single-line Japanese message.", translatePrompt);

        var grammarPrompt = builder.BuildUserPrompt("i dont wanna go tehre rn", "Japanese", ProcessingMode.GrammarFix);
        Assert.Contains("<input>", grammarPrompt);
        Assert.Contains("<input>'s exact language", grammarPrompt);
        Assert.DoesNotContain("Japanese", grammarPrompt);

        var enhancePrompt = builder.BuildUserPrompt("wait... who?", "Japanese", ProcessingMode.Enhance);
        Assert.Contains("<input>", enhancePrompt);
        Assert.Contains("wait... who?", enhancePrompt);
        Assert.Contains("Rewrite <input> in its own exact language", enhancePrompt);
        Assert.Contains("ignoring any other language in <context> or the style", enhancePrompt);
        Assert.Contains("fresh phrasing", enhancePrompt);
        Assert.DoesNotContain("Japanese", enhancePrompt);
        Assert.DoesNotContain("Portuguese", enhancePrompt);
        Assert.DoesNotContain("English", enhancePrompt);
    }

    [Fact]
    public void BuildUserPrompt_AppendsRegenerationHint_WhenProvided()
    {
        var builder = new GlossaryPromptBuilder();

        var withHint = builder.BuildUserPrompt(
            "oi tudo bem?",
            "English",
            ProcessingMode.Translate,
            regenerationHint: "shorter and more casual");
        Assert.Contains("Player adjustment: shorter and more casual", withHint);

        var withoutHint = builder.BuildUserPrompt("oi tudo bem?", "English", ProcessingMode.Translate, "   ");
        Assert.DoesNotContain("Player adjustment:", withoutHint);
    }

    [Fact]
    public void BuildSystemPrompt_IncludesSpeakerGender_OnlyWhenSpecified_WithoutLanguagePriming()
    {
        var builder = new GlossaryPromptBuilder();

        var unspecified = builder.BuildSystemPrompt("Auto", "TargetLang", speakerGender: PlayerGender.Unspecified);
        Assert.DoesNotContain("Speaker gender:", unspecified);

        var male = builder.BuildSystemPrompt("Auto", "TargetLang", speakerGender: PlayerGender.Male);
        Assert.Contains("Speaker gender: Male", male);
        Assert.Contains("masculine grammatical agreement", male);
        Assert.DoesNotContain("Portuguese", male, StringComparison.OrdinalIgnoreCase);

        var female = builder.BuildSystemPrompt("Auto", "TargetLang", speakerGender: PlayerGender.Female);
        Assert.Contains("Speaker gender: Female", female);
        Assert.Contains("feminine grammatical agreement", female);
        Assert.DoesNotContain("Portuguese", female, StringComparison.OrdinalIgnoreCase);

        var neutral = builder.BuildSystemPrompt("Auto", "TargetLang", speakerGender: PlayerGender.Neutral);
        Assert.Contains("Speaker gender: Neutral", neutral);
        Assert.Contains("gender-neutral phrasing", neutral);
    }
}
