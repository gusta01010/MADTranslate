using MADTranslate.Core.Parsing;
using Xunit;

namespace MADTranslate.Tests.Parsing;

public sealed class MadCommandParserTests
{
    [Theory]
    [InlineData(null, MadSubcommandKind.OpenWindow, "")]
    [InlineData("", MadSubcommandKind.OpenWindow, "")]
    [InlineData("   ", MadSubcommandKind.OpenWindow, "")]
    [InlineData("on", MadSubcommandKind.Enable, "")]
    [InlineData("OFF", MadSubcommandKind.Disable, "")]
    [InlineData("toggle", MadSubcommandKind.Toggle, "")]
    [InlineData("help", MadSubcommandKind.Help, "")]
    [InlineData("lang Japanese (Hiragana)", MadSubcommandKind.SetLanguage, "Japanese (Hiragana)")]
    [InlineData("mode grammar", MadSubcommandKind.SetMode, "grammar")]
    [InlineData("mode grammarly", MadSubcommandKind.SetMode, "grammar")]
    [InlineData("mode enhance", MadSubcommandKind.SetMode, "enhance")]
    [InlineData("mode polish", MadSubcommandKind.SetMode, "enhance")]
    [InlineData("mode translate", MadSubcommandKind.SetMode, "translate")]
    [InlineData("style Raid Callout", MadSubcommandKind.SetStyle, "Raid Callout")]
    [InlineData("style none", MadSubcommandKind.SetStyle, "none")]
    public void Parse_RecognizesValidSubcommands(string? input, MadSubcommandKind expectedKind, string expectedArg)
    {
        var parsed = MadCommandParser.Parse(input);
        Assert.Equal(expectedKind, parsed.Kind);
        Assert.Equal(expectedArg, parsed.Argument);
        Assert.Null(parsed.Error);
    }

    [Theory]
    [InlineData("lang")]
    [InlineData("mode")]
    [InlineData("mode invalid")]
    [InlineData("style")]
    [InlineData("foobar")]
    public void Parse_ReturnsInvalid_ForBadSubcommands(string input)
    {
        var parsed = MadCommandParser.Parse(input);
        Assert.Equal(MadSubcommandKind.Invalid, parsed.Kind);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }
}
