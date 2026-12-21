using TcheTranslate.Core.Models;
using TcheTranslate.Core.Providers;
using TcheTranslate.Core.Services;
using Xunit;

namespace TcheTranslate.Tests.Services;

public sealed class TranslationServiceTests
{
    [Fact]
    public async Task TranslateAsync_AlwaysCallsPrimaryProvider_ForFreshTranslation()
    {
        var primary = new FakeProvider("primary", _ => new TranslationResult(true, "hello", "primary", 42));
        var service = new TranslationService(primary);

        var req = new TranslationRequest("oi", "Portuguese", "English", ChatChannel.Say);
        var first = await service.TranslateAsync(req);
        var second = await service.TranslateAsync(req);

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.Equal("hello", second.TranslatedText);
        Assert.Equal(2, primary.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_ReturnsNoop_ForWhitespaceInput()
    {
        var primary = new FakeProvider("primary", _ => new TranslationResult(true, "should-not-call", "primary", 10));
        var service = new TranslationService(primary);

        var result = await service.TranslateAsync(new TranslationRequest("   ", "Auto", "English", ChatChannel.Say));

        Assert.True(result.Success);
        Assert.Equal("noop", result.ProviderId);
        Assert.Equal(0, primary.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_FailsOverToFallbackProvider_WhenPrimaryFails()
    {
        var primary = new FakeProvider("primary", _ => new TranslationResult(false, "", "primary", 10, ErrorMessage: "429"));
        var fallback = new FakeProvider("fallback", _ => new TranslationResult(true, "pull wall to wall", "fallback", 25));
        var service = new TranslationService(primary, fallback);

        var req = new TranslationRequest("puxa tudo", "Portuguese", "English", ChatChannel.Party);
        var result = await service.TranslateAsync(req);

        Assert.True(result.Success);
        Assert.Equal("fallback", result.ProviderId);
        Assert.Equal("pull wall to wall", result.TranslatedText);
        Assert.Equal(1, primary.CallCount);
        Assert.Equal(1, fallback.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_ReturnsCombinedError_WhenBothProvidersFail()
    {
        var primary = new FakeProvider("primary", _ => new TranslationResult(false, "", "primary", 10, ErrorMessage: "timeout"));
        var fallback = new FakeProvider("fallback", _ => new TranslationResult(false, "", "fallback", 15, ErrorMessage: "offline"));
        var service = new TranslationService(primary, fallback);

        var result = await service.TranslateAsync(new TranslationRequest("oi", "Auto", "English", ChatChannel.Say));

        Assert.False(result.Success);
        Assert.Contains("timeout", result.ErrorMessage);
        Assert.Contains("offline", result.ErrorMessage);
    }

    private sealed class FakeProvider(
        string id,
        Func<TranslationRequest, TranslationResult> handler) : ILlmTranslationProvider
    {
        public int CallCount { get; private set; }
        public string Id { get; } = id;
        public string DisplayName => Id;

        public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(handler(request));
        }
    }
}
