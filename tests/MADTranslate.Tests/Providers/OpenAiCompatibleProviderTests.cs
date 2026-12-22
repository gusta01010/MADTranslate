using System.Net;
using System.Text;
using System.Text.Json;
using MADTranslate.Core.Models;
using MADTranslate.Core.Providers;
using Xunit;

namespace MADTranslate.Tests.Providers;

public sealed class OpenAiCompatibleProviderTests
{
    [Fact]
    public async Task TranslateAsync_ReturnsCleanedTranslation_AndSendsExpectedPayload()
    {
        HttpRequestMessage? capturedRequest = null;
        string? capturedBody = null;

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedRequest = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            var json = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "\"pull everything\""
                      }
                    }
                  ]
                }
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var options = new OpenAiCompatibleOptions(
            BaseUrl: "https://api.example.com/v1/",
            ApiKey: "sk-test-123",
            Model: "gpt-4o-mini");

        var provider = new OpenAiCompatibleProvider(
            http,
            options,
            glossary: new Dictionary<string, string> { ["TB"] = "Tankbuster" });

        var result = await provider.TranslateAsync(new TranslationRequest(
            Text: "puxa tudo",
            SourceLanguage: "Portuguese (BR)",
            TargetLanguage: "English",
            Channel: ChatChannel.Party));

        Assert.True(result.Success);
        Assert.Equal("pull everything", result.TranslatedText);
        Assert.Equal("openai-compatible", result.ProviderId);
        Assert.NotNull(capturedRequest);
        Assert.Equal("https://api.example.com/v1/chat/completions", capturedRequest!.RequestUri!.ToString());
        Assert.Equal("Bearer", capturedRequest.Headers.Authorization?.Scheme);
        Assert.Equal("sk-test-123", capturedRequest.Headers.Authorization?.Parameter);

        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("gpt-4o-mini", doc.RootElement.GetProperty("model").GetString());
        Assert.False(doc.RootElement.TryGetProperty("max_tokens", out _));
        Assert.False(doc.RootElement.TryGetProperty("reasoning_effort", out _));
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Contains("Tankbuster", messages[0].GetProperty("content").GetString());
        Assert.DoesNotContain("⟦0⟧", messages[0].GetProperty("content").GetString());
        Assert.Contains("<source_text>", messages[1].GetProperty("content").GetString());
        Assert.Contains("puxa tudo", messages[1].GetProperty("content").GetString());
    }

    [Theory]
    [InlineData(256, ReasoningEffortMode.None, 256, "none")]
    [InlineData(512, ReasoningEffortMode.Minimal, 512, "minimal")]
    [InlineData(1024, ReasoningEffortMode.Low, 1024, "low")]
    public async Task TranslateAsync_SendsMaxTokensAndReasoningEffort_WhenConfigured(
        int maxTokens,
        ReasoningEffortMode reasoningMode,
        int expectedMaxTokens,
        string expectedReasoning)
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            var json = """
                {
                  "choices": [
                    {
                      "finish_reason": "stop",
                      "message": { "role": "assistant", "content": "hello" }
                    }
                  ]
                }
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions(
                "https://api.example.com/v1",
                "key",
                "model",
                MaxTokens: maxTokens,
                ReasoningEffort: reasoningMode));

        var result = await provider.TranslateAsync(new TranslationRequest("oi", "Auto", "English", ChatChannel.Say));

        Assert.True(result.Success);
        Assert.False(result.Truncated);
        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal(expectedMaxTokens, doc.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal(expectedReasoning, doc.RootElement.GetProperty("reasoning_effort").GetString());
    }

    [Fact]
    public async Task TranslateAsync_ReturnsActionableError_WhenFinishReasonLengthWithEmptyContent()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var json = """
                {
                  "choices": [
                    {
                      "finish_reason": "length",
                      "message": { "role": "assistant", "content": "" }
                    }
                  ]
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model", MaxTokens: 128));

        var result = await provider.TranslateAsync(new TranslationRequest("oi", "Auto", "English", ChatChannel.Say));

        Assert.False(result.Success);
        Assert.Contains("max_tokens", result.ErrorMessage);
        Assert.Contains("128", result.ErrorMessage);
    }

    [Fact]
    public async Task TranslateAsync_SetsTruncatedFlag_WhenFinishReasonLengthWithContent()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var json = """
                {
                  "choices": [
                    {
                      "finish_reason": "length",
                      "message": { "role": "assistant", "content": "partial reply" }
                    }
                  ]
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model", MaxTokens: 128));

        var result = await provider.TranslateAsync(new TranslationRequest("oi", "Auto", "English", ChatChannel.Say));

        Assert.True(result.Success);
        Assert.True(result.Truncated);
        Assert.Equal("partial reply", result.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_AppendsHint_WhenHttp400MentionsReasoning()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"error\":\"reasoning_effort none is not supported for this model\"}")
            }));

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model", ReasoningEffort: ReasoningEffortMode.None));

        var result = await provider.TranslateAsync(new TranslationRequest("oi", "Auto", "English", ChatChannel.Say));

        Assert.False(result.Success);
        Assert.Contains("400", result.ErrorMessage);
        Assert.Contains("Default or Minimal", result.ErrorMessage);
    }

    [Fact]
    public async Task TranslateAsync_StripsEchoedDelimitersAndQuotes()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var json = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "<<<\"でもそれイヤだああ >.<\">>>"
                      }
                    }
                  ]
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model"));

        var result = await provider.TranslateAsync(new TranslationRequest(
            "mas nao quero issoooo >.<", "Auto", "Japanese", ChatChannel.Say));

        Assert.True(result.Success);
        Assert.Equal("でもそれイヤだああ >.<", result.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_ExtractsOutputTag_AndStripsPreambleOrQuotes()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var json = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "Sure, here is the rewrite:\n<output>\"How are you holding up?\"</output>"
                      }
                    }
                  ]
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model"));

        var result = await provider.TranslateAsync(new TranslationRequest(
            "how are you?", "Auto", "English", ChatChannel.Say, Mode: ProcessingMode.Enhance));

        Assert.True(result.Success);
        Assert.Equal("How are you holding up?", result.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_StripsEchoedXmlInputTags()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var json = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "<input>Wait... who?</input>"
                      }
                    }
                  ]
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model"));

        var result = await provider.TranslateAsync(new TranslationRequest(
            "wait... who?", "Auto", "English", ChatChannel.Say, Mode: ProcessingMode.Enhance));

        Assert.True(result.Success);
        Assert.Equal("Wait... who?", result.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_GrammarFixMode_SendsGrammarPromptAndStyleInstructions()
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            var json = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "i don't wanna wipe again lol"
                      }
                    }
                  ]
                }
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model"));

        var result = await provider.TranslateAsync(new TranslationRequest(
            Text: "i dont wana wipe agian lol",
            SourceLanguage: "Auto",
            TargetLanguage: "Japanese",
            Channel: ChatChannel.Party,
            Mode: ProcessingMode.GrammarFix,
            StyleInstructions: "Sound super chill."));

        Assert.True(result.Success);
        Assert.Equal("i don't wanna wipe again lol", result.TranslatedText);

        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Contains("exact same language", messages[0].GetProperty("content").GetString());
        Assert.DoesNotContain("Sound super chill.", messages[0].GetProperty("content").GetString());
        Assert.Contains("Proofread and correct", messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task TranslateAsync_EnhanceMode_SendsStyleInstructionsAndSameChannelContext()
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            var json = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "Pray, might we seek a stalwart tank for P12S?"
                      }
                    }
                  ]
                }
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model"));

        var result = await provider.TranslateAsync(new TranslationRequest(
            Text: "need tank p12s",
            SourceLanguage: "Auto",
            TargetLanguage: "Japanese",
            Channel: ChatChannel.Party,
            RecentContext: ["[party] Alice: Who do we still need?"],
            Mode: ProcessingMode.Enhance,
            StyleInstructions: "Use refined Eorzean prose."));

        Assert.True(result.Success);
        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Contains("Use refined Eorzean prose.", messages[0].GetProperty("content").GetString());
        var userContent = messages[1].GetProperty("content").GetString()!;
        Assert.Contains("(channel: [party])", userContent);
        Assert.Contains("<chat_context>", userContent);
        Assert.Contains("[party] Alice: Who do we still need?", userContent);
        Assert.Contains("<source_text>", userContent);
        Assert.Contains("Rewrite the player's outgoing draft", userContent);
        Assert.Contains("<output>...</output>", userContent);
    }

    [Fact]
    public async Task TranslateAsync_ReturnsFailure_OnHttp429()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("{\"error\":\"rate_limit\"}")
            }));

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(
            http,
            new OpenAiCompatibleOptions("https://api.example.com/v1", "key", "model"));

        var result = await provider.TranslateAsync(new TranslationRequest(
            "oi", "Auto", "English", ChatChannel.Say));

        Assert.False(result.Success);
        Assert.Contains("429", result.ErrorMessage);
    }

    [Theory]
    [InlineData("https://api.openai.com/v1", "https://api.openai.com/v1/chat/completions")]
    [InlineData("https://api.openai.com/v1/", "https://api.openai.com/v1/chat/completions")]
    [InlineData("http://localhost:11434/v1/chat/completions", "http://localhost:11434/v1/chat/completions")]
    public void BuildChatCompletionsUri_NormalizesEndpoint(string baseUrl, string expected)
    {
        var uri = OpenAiCompatibleProvider.BuildChatCompletionsUri(baseUrl);
        Assert.Equal(expected, uri?.ToString());
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => responder(request, cancellationToken);
    }
}
