using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MADTranslate.Core.Context;
using MADTranslate.Core.Models;

namespace MADTranslate.Core.Providers;

/// <summary>
/// Translates chat messages via any OpenAI-compatible /chat/completions endpoint.
/// </summary>
public sealed class OpenAiCompatibleProvider : ILlmTranslationProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly OpenAiCompatibleOptions _options;
    private readonly GlossaryPromptBuilder _promptBuilder;
    private readonly IReadOnlyDictionary<string, string>? _glossary;
    private readonly string? _customInstructions;

    public OpenAiCompatibleProvider(
        HttpClient httpClient,
        OpenAiCompatibleOptions options,
        GlossaryPromptBuilder? promptBuilder = null,
        IReadOnlyDictionary<string, string>? glossary = null,
        string? customInstructions = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _promptBuilder = promptBuilder ?? new GlossaryPromptBuilder();
        _glossary = glossary;
        _customInstructions = customInstructions;
    }

    public string Id => _options.ProviderId;
    public string DisplayName => _options.DisplayName;

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();

        if (string.IsNullOrWhiteSpace(_options.BaseUrl))
        {
            return Failure(sw, "LLM Base URL is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_options.Model))
        {
            return Failure(sw, "LLM Model is not configured.");
        }

        var endpoint = BuildChatCompletionsUri(_options.BaseUrl);
        if (endpoint is null)
        {
            return Failure(sw, $"Invalid LLM Base URL: '{_options.BaseUrl}'.");
        }

        var hasPlaceholders = request.Text.Contains('⟦');
        var messages = new List<ChatMessagePayload>
        {
            new("system", _promptBuilder.BuildSystemPrompt(
                request.SourceLanguage,
                request.TargetLanguage,
                _glossary,
                _customInstructions,
                request.Mode,
                request.StyleInstructions,
                request.SpeakerGender,
                hasPlaceholders)),
            new("user", _promptBuilder.BuildUserPrompt(
                request.Text,
                request.TargetLanguage,
                request.Mode,
                request.RegenerationHint,
                request.SourceLanguage,
                request.RecentContext,
                request.Channel))
        };

        int? maxTokens = _options.MaxTokens > 0
            ? Math.Clamp(_options.MaxTokens, 16, 4096)
            : null;

        var reasoningEffort = _options.ReasoningEffort switch
        {
            ReasoningEffortMode.None => "none",
            ReasoningEffortMode.Minimal => "minimal",
            ReasoningEffortMode.Low => "low",
            _ => null
        };

        var payload = new ChatCompletionRequest(
            Model: _options.Model.Trim(),
            Messages: messages,
            Temperature: _options.Temperature,
            MaxTokens: maxTokens,
            ReasoningEffort: reasoningEffort);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonOptions),
                Encoding.UTF8,
                "application/json")
        };

        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey.Trim());
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var timeoutSeconds = Math.Clamp(_options.TimeoutSeconds, 1, 60);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            using var response = await _httpClient
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            var responseBody = await response.Content
                .ReadAsStringAsync(timeoutCts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var errorMessage = $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase}): {TruncateError(responseBody)}";
                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest &&
                    reasoningEffort is not null &&
                    responseBody.Contains("reasoning", StringComparison.OrdinalIgnoreCase))
                {
                    errorMessage += " Try setting Reasoning Effort to Default or Minimal for this model.";
                }

                return Failure(sw, errorMessage);
            }

            var parsed = JsonSerializer.Deserialize<ChatCompletionResponse>(responseBody, JsonOptions);
            var choice = parsed?.Choices?.FirstOrDefault();
            var content = choice?.Message?.Content;
            var hitLengthLimit = string.Equals(choice?.FinishReason, "length", StringComparison.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(content))
            {
                if (hitLengthLimit)
                {
                    var capInfo = maxTokens.HasValue ? $" ({maxTokens.Value})" : string.Empty;
                    return Failure(
                        sw,
                        $"LLM hit max_tokens{capInfo} before producing output (common with reasoning models). Increase Max Tokens or set 0 for provider default.");
                }

                return Failure(sw, "LLM returned an empty translation.");
            }

            var cleaned = ExtractAndCleanOutput(content);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return Failure(sw, "LLM returned an empty translation.");
            }
            sw.Stop();

            return new TranslationResult(
                Success: true,
                TranslatedText: cleaned,
                ProviderId: Id,
                LatencyMs: sw.ElapsedMilliseconds,
                Truncated: hitLengthLimit);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure(sw, $"Request timed out after {timeoutSeconds}s.");
        }
        catch (HttpRequestException ex)
        {
            return Failure(sw, $"Network error: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return Failure(sw, $"Invalid JSON response from LLM: {ex.Message}");
        }
    }

    public static Uri? BuildChatCompletionsUri(string baseUrl)
    {
        var trimmed = baseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out _))
        {
            return null;
        }

        if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri(trimmed, UriKind.Absolute);
        }

        return new Uri($"{trimmed}/chat/completions", UriKind.Absolute);
    }

    private static string ExtractAndCleanOutput(string text)
    {
        var current = text.Trim();

        var openIdx = current.IndexOf("<output>", StringComparison.OrdinalIgnoreCase);
        if (openIdx >= 0)
        {
            var innerStart = openIdx + "<output>".Length;
            var closeIdx = current.IndexOf("</output>", innerStart, StringComparison.OrdinalIgnoreCase);
            current = closeIdx >= 0
                ? current[innerStart..closeIdx].Trim()
                : current[innerStart..].Trim();
        }
        else if (current.EndsWith("</output>", StringComparison.OrdinalIgnoreCase))
        {
            current = current[..^"</output>".Length].Trim();
        }

        if (current.Length >= 27 &&
            current.StartsWith("<source_text>", StringComparison.OrdinalIgnoreCase) &&
            current.EndsWith("</source_text>", StringComparison.OrdinalIgnoreCase))
        {
            current = current["<source_text>".Length..^"</source_text>".Length].Trim();
        }

        if (current.Length >= 15 &&
            current.StartsWith("<input>", StringComparison.OrdinalIgnoreCase) &&
            current.EndsWith("</input>", StringComparison.OrdinalIgnoreCase))
        {
            current = current[7..^8].Trim();
        }

        if (current.Length >= 6 && current.StartsWith("<<<", StringComparison.Ordinal) && current.EndsWith(">>>", StringComparison.Ordinal))
        {
            current = current[3..^3].Trim();
        }

        if (current.Length >= 2 &&
            ((current[0] == '"' && current[^1] == '"') ||
             (current[0] == '\'' && current[^1] == '\'')))
        {
            current = current[1..^1].Trim();
        }

        return current;
    }

    private static string TruncateError(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "No response body";
        }

        var singleLine = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= 180 ? singleLine : $"{singleLine[..180]}...";
    }

    private TranslationResult Failure(Stopwatch sw, string error)
    {
        sw.Stop();
        return new TranslationResult(
            Success: false,
            TranslatedText: string.Empty,
            ProviderId: Id,
            LatencyMs: sw.ElapsedMilliseconds,
            ErrorMessage: error);
    }

    private sealed record ChatCompletionRequest(
        string Model,
        List<ChatMessagePayload> Messages,
        double Temperature,
        int? MaxTokens = null,
        string? ReasoningEffort = null);

    private sealed record ChatMessagePayload(string Role, string Content);

    private sealed class ChatCompletionResponse
    {
        public List<Choice>? Choices { get; set; }
    }

    private sealed class Choice
    {
        public MessageContent? Message { get; set; }
        public string? FinishReason { get; set; }
    }

    private sealed class MessageContent
    {
        public string? Content { get; set; }
    }
}
