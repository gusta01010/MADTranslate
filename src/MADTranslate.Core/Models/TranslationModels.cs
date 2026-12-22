namespace MADTranslate.Core.Models;

/// <summary>
/// Controls how outbound chat messages are processed by the LLM.
/// </summary>
public enum ProcessingMode
{
    Translate = 0,
    GrammarFix = 1,
    Enhance = 2
}

/// <summary>
/// Optional speaker gender hint for grammatical agreement in gendered languages (e.g. PT, ES, FR, JP pronouns).
/// </summary>
public enum PlayerGender
{
    Unspecified = 0,
    Male = 1,
    Female = 2,
    Neutral = 3
}

/// <summary>
/// Represents a single outbound translation, grammar-fix, or style-enhance request.
/// </summary>
public sealed record TranslationRequest(
    string Text,
    string SourceLanguage,
    string TargetLanguage,
    ChatChannel Channel,
    IReadOnlyList<string>? RecentContext = null,
    ProcessingMode Mode = ProcessingMode.Translate,
    string? StyleInstructions = null,
    string? RegenerationHint = null,
    PlayerGender SpeakerGender = PlayerGender.Unspecified);

/// <summary>
/// Represents the outcome of an outbound LLM request.
/// </summary>
public sealed record TranslationResult(
    bool Success,
    string TranslatedText,
    string ProviderId,
    long LatencyMs,
    string? ErrorMessage = null,
    bool Truncated = false);
