using TcheTranslate.Core.Parsing;
using Xunit;

namespace TcheTranslate.Tests.Parsing;

public sealed class TcheCommandParserTests
{
    [Theory]
    [InlineData(null, TcheSubcommandKind.OpenWindow, "")]
    [InlineData("", TcheSubcommandKind.OpenWindow, "")]
    [InlineData("   ", TcheSubcommandKind.OpenWindow, "")]
    [InlineData("on", TcheSubcommandKind.Enable, "")]
    [InlineData("OFF", TcheSubcommandKind.Disable, "")]
    [InlineData("toggle", TcheSubcommandKind.Toggle, "")]
    [InlineData("help", TcheSubcommandKind.Help, "")]
    [InlineData("lang Japanese (Hiragana)", TcheSubcommandKind.SetLanguage, "Japanese (Hiragana)")]
    [InlineData("mode grammar", TcheSubcommandKind.SetMode, "grammar")]
    [InlineData("mode grammarly", TcheSubcommandKind.SetMode, "grammar")]
    [InlineData("mode enhance", TcheSubcommandKind.SetMode, "enhance")]
    [InlineData("mode polish", TcheSubcommandKind.SetMode, "enhance")]
    [InlineData("mode translate", TcheSubcommandKind.SetMode, "translate")]
    [InlineData("style Raid Callout", TcheSubcommandKind.SetStyle, "Raid Callout")]
    [InlineData("style none", TcheSubcommandKind.SetStyle, "none")]
    public void Parse_RecognizesValidSubcommands(string? input, TcheSubcommandKind expectedKind, string expectedArg)
    {
        var parsed = TcheCommandParser.Parse(input);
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
        var parsed = TcheCommandParser.Parse(input);
        Assert.Equal(TcheSubcommandKind.Invalid, parsed.Kind);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }
}
