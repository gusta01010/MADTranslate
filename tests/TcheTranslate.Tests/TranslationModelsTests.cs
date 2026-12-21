using TcheTranslate.Core.Models;
using Xunit;

namespace TcheTranslate.Tests;

public sealed class TranslationModelsTests
{
    [Fact]
    public void TranslationRequest_StoresExpectedValues()
    {
        var req = new TranslationRequest(
            Text: "puxa tudo",
            SourceLanguage: "Portuguese (BR)",
            TargetLanguage: "English",
            Channel: ChatChannel.Party);

        Assert.Equal("puxa tudo", req.Text);
        Assert.Equal(ChatChannel.Party, req.Channel);
        Assert.Null(req.RecentContext);
    }
}
