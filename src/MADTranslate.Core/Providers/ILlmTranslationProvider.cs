using MADTranslate.Core.Models;

namespace MADTranslate.Core.Providers;

/// <summary>
/// Abstraction for an LLM-backed translation provider.
/// </summary>
public interface ILlmTranslationProvider
{
    string Id { get; }
    string DisplayName { get; }

    Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken = default);
}
