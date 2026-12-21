using TcheTranslate.Core.Models;

namespace TcheTranslate.Core.Context;

/// <summary>
/// Thread-safe per-channel rolling buffer of recent outbound translations
/// used to give LLM providers conversational continuity.
/// </summary>
public sealed class OutboundContextBuffer
{
    private readonly int _maxPerChannel;
    private readonly Lock _lock = new();
    private readonly Dictionary<ChatChannel, LinkedList<string>> _channels = new();

    public OutboundContextBuffer(int maxPerChannel = 10)
    {
        if (maxPerChannel <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPerChannel), "Max entries per channel must be positive.");
        }

        _maxPerChannel = maxPerChannel;
    }

    public void Add(ChatChannel channel, string original, string translated)
    {
        if (string.IsNullOrWhiteSpace(original) || string.IsNullOrWhiteSpace(translated))
        {
            return;
        }

        var entry = $"{original.Trim()} => {translated.Trim()}";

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

    public void Clear()
    {
        lock (_lock)
        {
            _channels.Clear();
        }
    }
}
