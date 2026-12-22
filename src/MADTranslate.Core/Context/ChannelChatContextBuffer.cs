using MADTranslate.Core.Models;

namespace MADTranslate.Core.Context;

/// <summary>
/// Thread-safe, strictly in-memory unified ring buffer holding recent chat messages
/// across channels, tagged by source channel (e.g. <c>[say]</c>, <c>[party]</c>, <c>[ls1]</c>)
/// and optionally marked <c>(you)</c> for the local player.
/// Private <see cref="ChatChannel.Tell"/> lines are only returned when sending in Tell/Reply.
/// </summary>
public sealed class ChannelChatContextBuffer
{
    private readonly int _maxMessages;
    private readonly Lock _lock = new();
    private readonly LinkedList<ContextEntry> _entries = new();

    public ChannelChatContextBuffer(int maxMessages = 80)
    {
        if (maxMessages <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxMessages), "Max messages must be positive.");
        }

        _maxMessages = maxMessages;
    }

    public void Add(ChatChannel channel, string? senderName, string? messageText, bool isLocalPlayer = false)
    {
        if (string.IsNullOrWhiteSpace(messageText))
        {
            return;
        }

        var cleanText = CollapseLineBreaks(messageText);
        if (string.IsNullOrWhiteSpace(cleanText))
        {
            return;
        }

        var cleanSender = CollapseLineBreaks(senderName);
        var formatted = FormatEntry(channel, cleanSender, cleanText, isLocalPlayer);

        lock (_lock)
        {
            _entries.AddLast(new ContextEntry(channel, formatted));
            while (_entries.Count > _maxMessages)
            {
                _entries.RemoveFirst();
            }
        }
    }

    /// <summary>
    /// Returns up to <paramref name="count"/> most recent tagged lines in chronological order.
    /// Includes all channels, except private <see cref="ChatChannel.Tell"/> entries are
    /// omitted when <paramref name="currentChannel"/> is not Tell/Reply.
    /// </summary>
    public IReadOnlyList<string> GetRecent(ChatChannel currentChannel, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<string>();
        }

        var allowTell = currentChannel is ChatChannel.Tell or ChatChannel.Reply;

        lock (_lock)
        {
            if (_entries.Count == 0)
            {
                return Array.Empty<string>();
            }

            var matching = new List<string>(Math.Min(count, _entries.Count));
            for (var node = _entries.Last; node is not null && matching.Count < count; node = node.Previous)
            {
                if (!allowTell && node.Value.Channel is ChatChannel.Tell or ChatChannel.Reply)
                {
                    continue;
                }

                matching.Add(node.Value.FormattedLine);
            }

            matching.Reverse();
            return matching;
        }
    }

    public int GetCount()
    {
        lock (_lock)
        {
            return _entries.Count;
        }
    }

    public string GetSummary()
    {
        lock (_lock)
        {
            if (_entries.Count == 0)
            {
                return "empty";
            }

            var counts = new Dictionary<ChatChannel, int>();
            foreach (var entry in _entries)
            {
                counts[entry.Channel] = counts.TryGetValue(entry.Channel, out var c) ? c + 1 : 1;
            }

            var parts = new List<string>(counts.Count);
            foreach (var (channel, count) in counts)
            {
                parts.Add($"[{FormatChannelTag(channel)}] ({count})");
            }

            return $"{_entries.Count} total — {string.Join(", ", parts)}";
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }

    public static string FormatChannelTag(ChatChannel channel) => channel switch
    {
        ChatChannel.Say => "say",
        ChatChannel.Party => "party",
        ChatChannel.Alliance => "alliance",
        ChatChannel.FreeCompany => "fc",
        ChatChannel.Shout => "shout",
        ChatChannel.Yell => "yell",
        ChatChannel.Tell or ChatChannel.Reply => "tell",
        ChatChannel.NoviceNetwork => "nn",
        ChatChannel.Emote => "emote",
        ChatChannel.Linkshell1 => "ls1",
        ChatChannel.Linkshell2 => "ls2",
        ChatChannel.Linkshell3 => "ls3",
        ChatChannel.Linkshell4 => "ls4",
        ChatChannel.Linkshell5 => "ls5",
        ChatChannel.Linkshell6 => "ls6",
        ChatChannel.Linkshell7 => "ls7",
        ChatChannel.Linkshell8 => "ls8",
        ChatChannel.CrossWorldLinkshell1 => "cwls1",
        ChatChannel.CrossWorldLinkshell2 => "cwls2",
        ChatChannel.CrossWorldLinkshell3 => "cwls3",
        ChatChannel.CrossWorldLinkshell4 => "cwls4",
        ChatChannel.CrossWorldLinkshell5 => "cwls5",
        ChatChannel.CrossWorldLinkshell6 => "cwls6",
        ChatChannel.CrossWorldLinkshell7 => "cwls7",
        ChatChannel.CrossWorldLinkshell8 => "cwls8",
        _ => "chat"
    };

    private static string FormatEntry(ChatChannel channel, string cleanSender, string cleanText, bool isLocalPlayer)
    {
        var tag = FormatChannelTag(channel);
        if (isLocalPlayer)
        {
            return string.IsNullOrWhiteSpace(cleanSender)
                ? $"[{tag}] (you): {cleanText}"
                : $"[{tag}] (you) {cleanSender}: {cleanText}";
        }

        return string.IsNullOrWhiteSpace(cleanSender)
            ? $"[{tag}] {cleanText}"
            : $"[{tag}] {cleanSender}: {cleanText}";
    }

    private static string CollapseLineBreaks(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        return input.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private readonly record struct ContextEntry(ChatChannel Channel, string FormattedLine);
}
