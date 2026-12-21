using TcheTranslate.Core.Parsing;
using Xunit;

namespace TcheTranslate.Tests.Parsing;

public sealed class TrivialChatFilterTests
{
    [Theory]
    [InlineData("o/")]
    [InlineData("\\o/")]
    [InlineData("gg")]
    [InlineData("TYFP")]
    [InlineData("lol")]
    [InlineData("ok")]
    [InlineData("brb")]
    [InlineData("rdy")]
    [InlineData("kkkkkkkkkk")]
    [InlineData("hahaha!")]
    [InlineData("hehe")]
    [InlineData("rsrsrs")]
    [InlineData(":d")]
    [InlineData(":D")]
    [InlineData("o.o")]
    [InlineData(">.<")]
    [InlineData("^^")]
    [InlineData("???")]
    [InlineData("!!!")]
    [InlineData("123")]
    [InlineData("...")]
    [InlineData("   ")]
    public void IsTrivial_ReturnsTrue_ForShorthandLaughterEmoticonsOrNumbers(string input)
    {
        Assert.True(TrivialChatFilter.IsTrivial(input));
    }

    [Theory]
    [InlineData("puxa tudo")]
    [InlineData("oi pessoal")]
    [InlineData("gg folks that was close")]
    [InlineData("onde comprou essa roupa? o.o")]
    [InlineData("stack mid")]
    [InlineData("mas nao quero issoooo >.<")]
    public void IsTrivial_ReturnsFalse_ForRealMessages(string input)
    {
        Assert.False(TrivialChatFilter.IsTrivial(input));
    }
}
