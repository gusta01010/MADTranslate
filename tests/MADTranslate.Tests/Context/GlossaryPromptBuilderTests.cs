using MADTranslate.Core.Context;
using MADTranslate.Core.Models;
using Xunit;

namespace MADTranslate.Tests.Context;

public sealed class GlossaryPromptBuilderTests
{
    [Fact]
    public void BuildSystemPrompt_TranslateMode_IncludesAntiEchoCasingStyleAndGlossary()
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

        Assert.Contains("whatever language the player writes", prompt);
        Assert.Contains("into English", prompt);
        Assert.Contains("Do NOT repeat or echo", prompt);
        Assert.Contains("capitalization and energy", prompt);
        Assert.Contains("Be concise and upbeat.", prompt);
        Assert.Contains("\"puxa tudo\" -> \"pull wall-to-wall\"", prompt);
        Assert.Contains("\"TB\" -> \"tankbuster\"", prompt);
        Assert.Contains("Keep a casual, friendly raid tone.", prompt);
        Assert.Contains("⟦0⟧", prompt);
    }

    [Fact]
    public void BuildSystemPrompt_GrammarFixMode_IgnoresStylePresetAndFixesWordOrder()
    {
        var builder = new GlossaryPromptBuilder();
        var prompt = builder.BuildSystemPrompt(
            sourceLanguage: "Auto",
            targetLanguage: "Japanese",
            mode: ProcessingMode.GrammarFix,
            styleInstructions: "Speak like a pirate captain!");

        Assert.Contains("proofreader and grammar corrector", prompt);
        Assert.Contains("SAME language as the input", prompt);
        Assert.Contains("Do NOT translate", prompt);
        Assert.Contains("scrambled word order", prompt);
        Assert.Contains("ohw are you", prompt);
        Assert.Contains("elongations and interjections", prompt);
        Assert.Contains("NEVER replace one emoticon with another", prompt);
        Assert.Contains("ebaaa :> legal", prompt);
        Assert.DoesNotContain("pirate captain", prompt);
        Assert.DoesNotContain("into Japanese", prompt);
    }

    [Fact]
    public void BuildSystemPrompt_EnhanceMode_AppliesStylePresetAndStaysSameLanguage()
    {
        var builder = new GlossaryPromptBuilder();
        var prompt = builder.BuildSystemPrompt(
            sourceLanguage: "Portuguese (BR)",
            targetLanguage: "Japanese",
            mode: ProcessingMode.Enhance,
            styleInstructions: "Speak in refined archaic Eorzean prose.");

        Assert.Contains("style editor", prompt);
        Assert.Contains("EXACT same language", prompt);
        Assert.Contains("NEVER translate the input to English", prompt);
        Assert.Contains("strictly Portuguese (BR)", prompt);
        Assert.Contains("do NOT switch to English", prompt);
        Assert.Contains("Speak in refined archaic Eorzean prose.", prompt);
        Assert.Contains("Do NOT invent new facts", prompt);
        Assert.Contains("Do NOT prepend greetings", prompt);
        Assert.Contains("bora logo que to sem tempo", prompt);
        Assert.DoesNotContain("into Japanese", prompt);
    }

    [Fact]
    public void BuildUserPrompt_FramesMessageAccordingToMode()
    {
        var builder = new GlossaryPromptBuilder();

        var translatePrompt = builder.BuildUserPrompt("mas nao quero issoooo >.<", "Japanese", ProcessingMode.Translate);
        Assert.Contains("into Japanese", translatePrompt);
        Assert.Contains("<<<mas nao quero issoooo >.<>>>", translatePrompt);

        var grammarPrompt = builder.BuildUserPrompt("i dont wanna go tehre rn", "Japanese", ProcessingMode.GrammarFix);
        Assert.Contains("SAME language", grammarPrompt);
        Assert.Contains("<<<i dont wanna go tehre rn>>>", grammarPrompt);

        var enhancePrompt = builder.BuildUserPrompt("lf tank p12s", "Japanese", ProcessingMode.Enhance);
        Assert.Contains("Rewrite and polish ONLY this new FFXIV chat message", enhancePrompt);
        Assert.Contains("do NOT repeat greetings", enhancePrompt);
        Assert.Contains("do NOT translate to English", enhancePrompt);
        Assert.Contains("<<<lf tank p12s>>>", enhancePrompt);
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
        Assert.Contains("Additional adjustment requested by the player: shorter and more casual", withHint);

        var withoutHint = builder.BuildUserPrompt("oi tudo bem?", "English", ProcessingMode.Translate, "   ");
        Assert.DoesNotContain("Additional adjustment", withoutHint);
    }
}
