using TcheTranslate.Core.Models;

namespace TcheTranslate.Core.Context;

/// <summary>
/// Thread-safe, strictly in-memory per-channel ring buffer holding recent chat messages
/// (from both other players and the local player) so outgoing LLM requests understand
/// the active conversation without leaking context across channels.
/// </summary>
public sealed class ChannelChatContextBuffer
{
    private readonly int _maxPerChannel;
    private readonly Lock _lock = new();
    private readonly Dictionary<ChatChannel, LinkedList<string>> _channels = new();

    public ChannelChatContextBuffer(int maxPerChannel = 20)
    {
        if (maxPerChannel <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPerChannel), "Max messages per channel must be positive.");
        }

        _maxPerChannel = maxPerChannel;
    }

    public void Add(ChatChannel channel, string? senderName, string? messageText)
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
        var entry = string.IsNullOrWhiteSpace(cleanSender)
            ? cleanText
            : $"{cleanSender}: {cleanText}";

        lock (_lock)
        {
            if (!_channels.TryGetValue(channel, out var list))
            {
                list = new LinkedList<string>();
                _channels[channel] = list;
            }

            list.AddLast(entry);
            while (list.Count > _maxPerChannel)
            {
                list.RemoveFirst();
            }
        }
    }

    public IReadOnlyList<string> GetRecent(ChatChannel channel, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<string>();
        }

        lock (_lock)
        {
            if (!_channels.TryGetValue(channel, out var list) || list.Count == 0)
            {
                return Array.Empty<string>();
            }

            var take = Math.Min(count, list.Count);
            var result = new List<string>(take);
            var skip = list.Count - take;
            var index = 0;

            foreach (var item in list)
            {
                if (index++ >= skip)
                {
                    result.Add(item);
                }
            }

            return result;
        }
    }

    public int GetCount(ChatChannel channel)
    {
        lock (_lock)
        {
            return _channels.TryGetValue(channel, out var list) ? list.Count : 0;
        }
    }

    public string GetSummary()
    {
        lock (_lock)
        {
            if (_channels.Count == 0)
            {
                return "empty";
            }

            var parts = new List<string>(_channels.Count);
            foreach (var (channel, list) in _channels)
            {
                if (list.Count > 0)
                {
                    parts.Add($"{channel} ({list.Count})");
                }
            }

            return parts.Count > 0 ? string.Join(", ", parts) : "empty";
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _channels.Clear();
        }
    }

    private static string CollapseLineBreaks(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        return input.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
}
