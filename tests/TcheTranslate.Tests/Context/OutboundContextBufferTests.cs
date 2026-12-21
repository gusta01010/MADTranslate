using TcheTranslate.Core.Context;
using TcheTranslate.Core.Models;
using Xunit;

namespace TcheTranslate.Tests.Context;

public sealed class OutboundContextBufferTests
{
    [Fact]
    public void AddAndGetRecent_IsolatesChannelsAndPreservesChronologicalOrder()
    {
        var buffer = new OutboundContextBuffer(maxPerChannel: 3);

        buffer.Add(ChatChannel.Party, "oi", "hi");
        buffer.Add(ChatChannel.Party, "pronto?", "ready?");
        buffer.Add(ChatChannel.Say, "valeu", "thanks");
        buffer.Add(ChatChannel.Party, "puxa tudo", "pull wall-to-wall");
        buffer.Add(ChatChannel.Party, "boa", "nice");

        var partyRecent = buffer.GetRecent(ChatChannel.Party, 2);
        Assert.Equal(2, partyRecent.Count);
        Assert.Equal("puxa tudo => pull wall-to-wall", partyRecent[0]);
        Assert.Equal("boa => nice", partyRecent[1]);

        var sayRecent = buffer.GetRecent(ChatChannel.Say, 5);
        Assert.Single(sayRecent);
        Assert.Equal("valeu => thanks", sayRecent[0]);
    }

    [Fact]
    public void Clear_RemovesAllStoredContext()
    {
        var buffer = new OutboundContextBuffer();
        buffer.Add(ChatChannel.FreeCompany, "oi", "hi");

        buffer.Clear();

        Assert.Empty(buffer.GetRecent(ChatChannel.FreeCompany, 5));
    }
}
