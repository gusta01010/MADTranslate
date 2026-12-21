using TcheTranslate.Core.Models;
using TcheTranslate.Core.Providers;

namespace TcheTranslate.Core.Services;

/// <summary>
/// Routes outbound translation requests to the primary LLM provider with
/// optional EchoXIV-style auto-failover to a fallback provider.
/// </summary>
public sealed class TranslationService
{
    private readonly ILlmTranslationProvider _primaryProvider;
    private readonly ILlmTranslationProvider? _fallbackProvider;

    public TranslationService(
        ILlmTranslationProvider primaryProvider,
        ILlmTranslationProvider? fallbackProvider = null)
    {
        _primaryProvider = primaryProvider ?? throw new ArgumentNullException(nameof(primaryProvider));
        _fallbackProvider = fallbackProvider;
    }

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return new TranslationResult(
                Success: true,
                TranslatedText: request.Text,
                ProviderId: "noop",
                LatencyMs: 0);
        }

        var primaryResult = await _primaryProvider
            .TranslateAsync(request, cancellationToken)
            .ConfigureAwait(false);

        if (primaryResult.Success || _fallbackProvider is null)
        {
            return primaryResult;
        }

        var fallbackResult = await _fallbackProvider
            .TranslateAsync(request, cancellationToken)
            .ConfigureAwait(false);

        if (fallbackResult.Success)
        {
            return fallbackResult;
        }

        return new TranslationResult(
            Success: false,
            TranslatedText: string.Empty,
            ProviderId: $"{_primaryProvider.Id}->{_fallbackProvider.Id}",
            LatencyMs: primaryResult.LatencyMs + fallbackResult.LatencyMs,
            ErrorMessage: $"Primary ({_primaryProvider.Id}): {primaryResult.ErrorMessage} | Fallback ({_fallbackProvider.Id}): {fallbackResult.ErrorMessage}");
    }
}
