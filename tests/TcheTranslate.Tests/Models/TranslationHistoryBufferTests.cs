using TcheTranslate.Core.Models;
using Xunit;

namespace TcheTranslate.Tests.Models;

public sealed class TranslationHistoryBufferTests
{
    [Fact]
    public void Add_StoresNewestFirstAndEnforcesCapacity()
    {
        var buffer = new TranslationHistoryBuffer(capacity: 2);

        buffer.Add(new TranslationHistoryEntry(DateTimeOffset.UtcNow, ChatChannel.Say, "English", "a", "A", "primary", 10, true));
        buffer.Add(new TranslationHistoryEntry(DateTimeOffset.UtcNow, ChatChannel.Party, "English", "b", "B", "primary", 20, true));
        buffer.Add(new TranslationHistoryEntry(DateTimeOffset.UtcNow, ChatChannel.FreeCompany, "Japanese", "c", "C", "fallback", 30, true));

        var snapshot = buffer.Snapshot();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal("c", snapshot[0].OriginalText);
        Assert.Equal("b", snapshot[1].OriginalText);

        buffer.Clear();
        Assert.Empty(buffer.Snapshot());
    }
}
