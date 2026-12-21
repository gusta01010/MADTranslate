namespace TcheTranslate.Core.Providers;

/// <summary>
/// Configuration for an OpenAI-compatible chat completions endpoint
/// (OpenAI, Groq, OpenRouter, DeepSeek, LM Studio, Ollama /v1, etc.).
/// </summary>
public sealed record OpenAiCompatibleOptions(
    string BaseUrl,
    string ApiKey,
    string Model,
    double Temperature = 0.15,
    int TimeoutSeconds = 8,
    string ProviderId = "openai-compatible",
    string DisplayName = "OpenAI-Compatible LLM");
