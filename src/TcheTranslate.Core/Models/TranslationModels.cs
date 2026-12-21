namespace TcheTranslate.Core.Models;

/// <summary>
/// Represents a single outbound translation request.
/// </summary>
public sealed record TranslationRequest(
    string Text,
    string SourceLanguage,
    string TargetLanguage,
    ChatChannel Channel,
    IReadOnlyList<string>? RecentContext = null);

/// <summary>
/// Represents the outcome of an outbound translation attempt.
/// </summary>
public sealed record TranslationResult(
    bool Success,
    string TranslatedText,
    string ProviderId,
    long LatencyMs,
    string? ErrorMessage = null);
