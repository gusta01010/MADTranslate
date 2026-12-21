namespace TcheTranslate.Core.Models;

/// <summary>
/// Per-channel outbound translation settings.
/// </summary>
public sealed class ChannelRule
{
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Optional target language override for this channel (empty = use global TargetLanguage).
    /// </summary>
    public string TargetLanguageOverride { get; set; } = string.Empty;
}

/// <summary>
/// Custom FFXIV glossary mapping injected into the LLM system prompt.
/// </summary>
public sealed class GlossaryEntry
{
    public string Term { get; set; } = string.Empty;
    public string Translation { get; set; } = string.Empty;
}

/// <summary>
/// Immutable record of an outbound translation attempt shown in the History/Debug UI.
/// </summary>
public sealed record TranslationHistoryEntry(
    DateTimeOffset Timestamp,
    ChatChannel Channel,
    string TargetLanguage,
    string OriginalText,
    string TranslatedText,
    string ProviderId,
    long LatencyMs,
    bool Success,
    string? ErrorMessage = null);

/// <summary>
/// Thread-safe ring buffer of recent outbound translations for the History/Debug UI.
/// </summary>
public sealed class TranslationHistoryBuffer
{
    private readonly int _capacity;
    private readonly Lock _lock = new();
    private readonly LinkedList<TranslationHistoryEntry> _entries = new();

    public TranslationHistoryBuffer(int capacity = 50)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
        }

        _capacity = capacity;
    }

    public void Add(TranslationHistoryEntry entry)
    {
        lock (_lock)
        {
            _entries.AddFirst(entry);
            while (_entries.Count > _capacity)
            {
                _entries.RemoveLast();
            }
        }
    }

    public IReadOnlyList<TranslationHistoryEntry> Snapshot()
    {
        lock (_lock)
        {
            return _entries.ToArray();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }
}
