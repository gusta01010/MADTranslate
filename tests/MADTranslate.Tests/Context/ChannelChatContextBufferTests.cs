using MADTranslate.Core.Context;
using MADTranslate.Core.Models;
using Xunit;

namespace MADTranslate.Tests.Context;

public sealed class ChannelChatContextBufferTests
{
    [Fact]
    public void AddAndGetRecent_CombinesChannelsWithTagsAndMarksLocalPlayer()
    {
        var buffer = new ChannelChatContextBuffer(maxMessages: 20);

        buffer.Add(ChatChannel.Say, "Alice", "nice glam!");
        buffer.Add(ChatChannel.Party, "Bob", "Are you tanking?", isLocalPlayer: true);
        buffer.Add(ChatChannel.Linkshell1, "Carlos", "roulette?");
        buffer.Add(ChatChannel.CrossWorldLinkshell3, "Dana", "queueing now");

        var party = buffer.GetRecent(ChatChannel.Party, 10);
        Assert.Equal(4, party.Count);
        Assert.Equal("[say] Alice: nice glam!", party[0]);
        Assert.Equal("[party] (you) Bob: Are you tanking?", party[1]);
        Assert.Equal("[ls1] Carlos: roulette?", party[2]);
        Assert.Equal("[cwls3] Dana: queueing now", party[3]);
    }

    [Fact]
    public void GetRecent_ExcludesTellFromPublicChannels_ButIncludesInTellAndReply()
    {
        var buffer = new ChannelChatContextBuffer(maxMessages: 20);

        buffer.Add(ChatChannel.Say, "Alice", "hello everyone");
        buffer.Add(ChatChannel.Tell, "SecretFriend", "whisper secret");
        buffer.Add(ChatChannel.Party, "Bob", "ready?");

        var party = buffer.GetRecent(ChatChannel.Party, 10);
        Assert.Equal(2, party.Count);
        Assert.Equal("[say] Alice: hello everyone", party[0]);
        Assert.Equal("[party] Bob: ready?", party[1]);

        var tell = buffer.GetRecent(ChatChannel.Tell, 10);
        Assert.Equal(3, tell.Count);
        Assert.Contains("[tell] SecretFriend: whisper secret", tell);

        var reply = buffer.GetRecent(ChatChannel.Reply, 10);
        Assert.Equal(3, reply.Count);
        Assert.Contains("[tell] SecretFriend: whisper secret", reply);
    }

    [Fact]
    public void Add_EnforcesUnifiedMaxCapacityOf80()
    {
        var buffer = new ChannelChatContextBuffer(maxMessages: 80);

        for (var i = 1; i <= 85; i++)
        {
            var ch = i % 2 == 0 ? ChatChannel.Party : ChatChannel.Say;
            buffer.Add(ch, "P", $"msg-{i}");
        }

        Assert.Equal(80, buffer.GetCount());
        var recent = buffer.GetRecent(ChatChannel.Party, 80);
        Assert.Equal("[party] P: msg-6", recent[0]);
        Assert.Equal("[say] P: msg-85", recent[^1]);
    }

    [Fact]
    public void Add_SkipsWhitespaceAndCollapsesNewlines()
    {
        var buffer = new ChannelChatContextBuffer();
        buffer.Add(ChatChannel.Say, "Alice", "   ");
        buffer.Add(ChatChannel.Say, "Bob", "line1\r\nline2");

        Assert.Equal(1, buffer.GetCount());
        Assert.Equal("[say] Bob: line1 line2", buffer.GetRecent(ChatChannel.Say, 5)[0]);
    }

    [Fact]
    public void Clear_RemovesUnifiedHistoryAndResetsSummary()
    {
        var buffer = new ChannelChatContextBuffer();
        Assert.Equal("empty", buffer.GetSummary());

        buffer.Add(ChatChannel.FreeCompany, "Alice", "hello");
        buffer.Add(ChatChannel.Party, "Bob", "ready?");
        Assert.Contains("2 total", buffer.GetSummary());
        Assert.Contains("[fc] (1)", buffer.GetSummary());
        Assert.Contains("[party] (1)", buffer.GetSummary());

        buffer.Clear();

        Assert.Equal(0, buffer.GetCount());
        Assert.Empty(buffer.GetRecent(ChatChannel.FreeCompany, 5));
        Assert.Equal("empty", buffer.GetSummary());
    }
}
