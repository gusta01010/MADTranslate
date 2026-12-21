using TcheTranslate.Core.Models;
using TcheTranslate.Core.Parsing;
using Xunit;

namespace TcheTranslate.Tests.Parsing;

public sealed class OutboundCommandParserTests
{
    private readonly OutboundCommandParser _parser = new();

    [Fact]
    public void Parse_PlainMessage_TranslatesOnActiveDefault()
    {
        var result = _parser.Parse("bora puxar tudo");

        Assert.Equal(OutboundAction.Translate, result.Action);
        Assert.Equal(ChatChannel.ActiveDefault, result.Channel);
        Assert.Equal(string.Empty, result.CommandPrefix);
        Assert.Equal("bora puxar tudo", result.Body);
    }

    [Theory]
    [InlineData("/p puxa tudo", ChatChannel.Party, "/p ", "puxa tudo")]
    [InlineData("/party pronto?", ChatChannel.Party, "/party ", "pronto?")]
    [InlineData("/fc boa noite", ChatChannel.FreeCompany, "/fc ", "boa noite")]
    [InlineData("/s ola", ChatChannel.Say, "/s ", "ola")]
    [InlineData("/sh vendendo materia", ChatChannel.Shout, "/sh ", "vendendo materia")]
    [InlineData("/a stack no B", ChatChannel.Alliance, "/a ", "stack no B")]
    [InlineData("/cwl3 alguem pra roleta?", ChatChannel.CrossWorldLinkshell3, "/cwl3 ", "alguem pra roleta?")]
    [InlineData("/l1 oi", ChatChannel.Linkshell1, "/l1 ", "oi")]
    [InlineData("/r ja vou", ChatChannel.Reply, "/r ", "ja vou")]
    public void Parse_ChatCommands_ExtractsChannelAndPrefix(
        string input,
        ChatChannel expectedChannel,
        string expectedPrefix,
        string expectedBody)
    {
        var result = _parser.Parse(input);

        Assert.Equal(OutboundAction.Translate, result.Action);
        Assert.Equal(expectedChannel, result.Channel);
        Assert.Equal(expectedPrefix, result.CommandPrefix);
        Assert.Equal(expectedBody, result.Body);
    }

    [Theory]
    [InlineData("/t Cloud Strife@Cactuar oi tudo bem", "/t Cloud Strife@Cactuar ", "oi tudo bem")]
    [InlineData("/tell Y'shtola Rhul bora raid", "/tell Y'shtola Rhul ", "bora raid")]
    public void Parse_TellCommand_PreservesRecipientAndTranslatesBody(
        string input,
        string expectedPrefix,
        string expectedBody)
    {
        var result = _parser.Parse(input);

        Assert.Equal(OutboundAction.Translate, result.Action);
        Assert.Equal(ChatChannel.Tell, result.Channel);
        Assert.Equal(expectedPrefix, result.CommandPrefix);
        Assert.Equal(expectedBody, result.Body);
    }

    [Theory]
    [InlineData("/ac \"Fire IV\" <t>")]
    [InlineData("/macroicon \"Sprint\"")]
    [InlineData("/echo debug test")]
    [InlineData("/gpose")]
    [InlineData("/tche")]
    [InlineData("/p")]
    [InlineData("/fc   ")]
    [InlineData("/t Cloud Strife@Cactuar")]
    public void Parse_NonChatOrEmptyBodyCommands_PassThrough(string input)
    {
        var result = _parser.Parse(input);

        Assert.Equal(OutboundAction.PassThrough, result.Action);
    }

    [Fact]
    public void Parse_LeadingBypassPrefix_StripsPrefix()
    {
        var result = _parser.Parse("!raw /p o/");

        Assert.Equal(OutboundAction.BypassAndStrip, result.Action);
        Assert.Equal(string.Empty, result.CommandPrefix);
        Assert.Equal("/p o/", result.Body);
    }

    [Fact]
    public void Parse_BypassPrefixAfterChannelCommand_PreservesChannelAndStripsBypass()
    {
        var result = _parser.Parse("/p !raw o/");

        Assert.Equal(OutboundAction.BypassAndStrip, result.Action);
        Assert.Equal(ChatChannel.Party, result.Channel);
        Assert.Equal("/p ", result.CommandPrefix);
        Assert.Equal("o/", result.Body);
    }
}
