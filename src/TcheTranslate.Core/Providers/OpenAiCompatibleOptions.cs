namespace TcheTranslate.Core.Providers;

/// <summary>
/// Optional OpenAI-compatible <c>reasoning_effort</c> hint sent to providers/models that support it.
/// </summary>
public enum ReasoningEffortMode
{
    /// <summary>Omit the field and let the provider/model decide (safest across all endpoints).</summary>
    Default = 0,

    /// <summary>Send <c>"reasoning_effort": "none"</c> to disable thinking where supported.</summary>
    None = 1,

    /// <summary>Send <c>"reasoning_effort": "minimal"</c> for models that reject <c>"none"</c>.</summary>
    Minimal = 2,

    /// <summary>Send <c>"reasoning_effort": "low"</c>.</summary>
    Low = 3
}

/// <summary>
/// Configuration for an OpenAI-compatible chat completions endpoint
/// (OpenAI, NanoGPT, Groq, OpenRouter, DeepSeek, LM Studio, Ollama /v1, etc.).
/// </summary>
public sealed record OpenAiCompatibleOptions(
    string BaseUrl,
    string ApiKey,
    string Model,
    double Temperature = 0.15,
    int TimeoutSeconds = 8,
    string ProviderId = "openai-compatible",
    string DisplayName = "OpenAI-Compatible LLM",
    int MaxTokens = 0,
    ReasoningEffortMode ReasoningEffort = ReasoningEffortMode.Default);
