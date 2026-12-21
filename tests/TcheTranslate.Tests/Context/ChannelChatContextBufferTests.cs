using TcheTranslate.Core.Context;
using TcheTranslate.Core.Models;
using Xunit;

namespace TcheTranslate.Tests.Context;

public sealed class ChannelChatContextBufferTests
{
    [Fact]
    public void AddAndGetRecent_IsolatesChannelsStrictlyAndPreservesOrder()
    {
        var buffer = new ChannelChatContextBuffer(maxPerChannel: 20);

        buffer.Add(ChatChannel.Party, "Alice", "Are you tanking?");
        buffer.Add(ChatChannel.Say, "Bob", "nice glam!");
        buffer.Add(ChatChannel.Party, "Carlos", "ready when you are");
        buffer.Add(ChatChannel.CrossWorldLinkshell3, "Dana", "roulette?");

        var party = buffer.GetRecent(ChatChannel.Party, 10);
        Assert.Equal(2, party.Count);
        Assert.Equal("Alice: Are you tanking?", party[0]);
        Assert.Equal("Carlos: ready when you are", party[1]);

        var say = buffer.GetRecent(ChatChannel.Say, 10);
        Assert.Single(say);
        Assert.Equal("Bob: nice glam!", say[0]);

        var cwls3 = buffer.GetRecent(ChatChannel.CrossWorldLinkshell3, 10);
        Assert.Single(cwls3);
        Assert.Equal("Dana: roulette?", cwls3[0]);
    }

    [Fact]
    public void Add_EnforcesMaxCapacityOf20PerChannel()
    {
        var buffer = new ChannelChatContextBuffer(maxPerChannel: 20);

        for (var i = 1; i <= 25; i++)
        {
            buffer.Add(ChatChannel.Party, "P", $"msg-{i}");
        }

        Assert.Equal(20, buffer.GetCount(ChatChannel.Party));
        var recent = buffer.GetRecent(ChatChannel.Party, 20);
        Assert.Equal("P: msg-6", recent[0]);
        Assert.Equal("P: msg-25", recent[^1]);
    }

    [Fact]
    public void Add_SkipsWhitespaceAndCollapsesNewlines()
    {
        var buffer = new ChannelChatContextBuffer();
        buffer.Add(ChatChannel.Say, "Alice", "   ");
        buffer.Add(ChatChannel.Say, "Bob", "line1\r\nline2");

        Assert.Equal(1, buffer.GetCount(ChatChannel.Say));
        Assert.Equal("Bob: line1 line2", buffer.GetRecent(ChatChannel.Say, 5)[0]);
    }

    [Fact]
    public void Clear_RemovesAllChannelHistory()
    {
        var buffer = new ChannelChatContextBuffer();
        Assert.Equal("empty", buffer.GetSummary());

        buffer.Add(ChatChannel.FreeCompany, "Alice", "hello");
        buffer.Add(ChatChannel.Party, "Bob", "ready?");
        Assert.Contains("FreeCompany (1)", buffer.GetSummary());
        Assert.Contains("Party (1)", buffer.GetSummary());

        buffer.Clear();

        Assert.Equal(0, buffer.GetCount(ChatChannel.FreeCompany));
        Assert.Empty(buffer.GetRecent(ChatChannel.FreeCompany, 5));
        Assert.Equal("empty", buffer.GetSummary());
    }
}
