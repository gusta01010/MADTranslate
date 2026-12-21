using TcheTranslate.Core.Context;
using Xunit;

namespace TcheTranslate.Tests.Context;

public sealed class GlossaryPromptBuilderTests
{
    [Fact]
    public void BuildSystemPrompt_IncludesAntiEchoCasingGlossaryAndCustomInstructions()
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
            customInstructions: "Keep a casual, friendly raid tone.");

        Assert.Contains("whatever language the player writes", prompt);
        Assert.Contains("into English", prompt);
        Assert.Contains("Do NOT repeat or echo", prompt);
        Assert.Contains("capitalization and energy", prompt);
        Assert.Contains("\"puxa tudo\" -> \"pull wall-to-wall\"", prompt);
        Assert.Contains("\"TB\" -> \"tankbuster\"", prompt);
        Assert.Contains("Keep a casual, friendly raid tone.", prompt);
        Assert.Contains("⟦0⟧", prompt);
    }

    [Fact]
    public void BuildUserPrompt_FramesMessageWithTargetLanguageAndDelimiters()
    {
        var builder = new GlossaryPromptBuilder();
        var userPrompt = builder.BuildUserPrompt("mas nao quero issoooo >.<", "Japanese");

        Assert.Contains("into Japanese", userPrompt);
        Assert.Contains("<<<mas nao quero issoooo >.<>>>", userPrompt);
    }
}
