using TcheTranslate.Core.Models;

namespace TcheTranslate.Core.Providers;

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
