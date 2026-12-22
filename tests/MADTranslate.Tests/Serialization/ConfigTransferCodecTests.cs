using System.Text.Json;
using MADTranslate.Core.Models;
using MADTranslate.Core.Providers;
using MADTranslate.Core.Serialization;
using Xunit;

namespace MADTranslate.Tests.Serialization;

public sealed class ConfigTransferCodecTests
{
    [Fact]
    public void StylePresets_ExportAndImportEnvelope_RoundTrips()
    {
        var source = new[]
        {
            new StylePreset { Name = "Raid Callout", Instructions = "Be ultra-concise." },
            new StylePreset { Name = "Sprout", Instructions = "Friendly and curious." }
        };

        var json = ConfigTransferCodec.ExportStylePresets(source);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("madtranslate.presets", doc.RootElement.GetProperty("format").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());

        var imported = ConfigTransferCodec.ImportStylePresets(json);
        Assert.True(imported.Success);
        Assert.Equal(0, imported.SkippedCount);
        Assert.NotNull(imported.Value);
        Assert.Equal(2, imported.Value!.Count);
        Assert.Equal("Raid Callout", imported.Value[0].Name);
        Assert.Equal("Be ultra-concise.", imported.Value[0].Instructions);
        Assert.Equal("Sprout", imported.Value[1].Name);
    }

    [Fact]
    public void StylePresets_Import_AcceptsRawArrayAndSingleObject()
    {
        var rawArray = """
            [
              { "name": "Casual", "instructions": "Keep it short." },
              { "name": "   ", "instructions": "Ignored blank name" },
              { "name": "casual", "instructions": "Updated short style." }
            ]
            """;

        var fromArray = ConfigTransferCodec.ImportStylePresets(rawArray);
        Assert.True(fromArray.Success);
        Assert.Equal(1, fromArray.SkippedCount);
        Assert.Single(fromArray.Value!);
        Assert.Equal("Updated short style.", fromArray.Value![0].Instructions);

        var singleObj = """{ "Name": "Formal", "Instructions": "Use polite phrasing." }""";
        var fromSingle = ConfigTransferCodec.ImportStylePresets(singleObj);
        Assert.True(fromSingle.Success);
        Assert.Single(fromSingle.Value!);
        Assert.Equal("Formal", fromSingle.Value![0].Name);
    }

    [Fact]
    public void MergeStylePresets_MergeAndReplaceAll_BehaveCorrectly()
    {
        var target = new List<StylePreset>
        {
            new() { Name = "Casual", Instructions = "Old casual" },
            new() { Name = "KeepMe", Instructions = "Stay here" }
        };

        var incoming = new List<StylePreset>
        {
            new() { Name = "casual", Instructions = "New casual" },
            new() { Name = "Raid", Instructions = "Fast callouts" }
        };

        var mergeSummary = ConfigTransferCodec.MergeStylePresets(target, incoming, replaceAll: false);
        Assert.Equal(1, mergeSummary.Added);
        Assert.Equal(1, mergeSummary.Updated);
        Assert.Equal(3, mergeSummary.Total);
        Assert.Equal("New casual", target[0].Instructions);
        Assert.Equal("KeepMe", target[1].Name);
        Assert.Equal("Raid", target[2].Name);

        var replaceSummary = ConfigTransferCodec.MergeStylePresets(target, incoming, replaceAll: true);
        Assert.Equal(2, replaceSummary.Added);
        Assert.Equal(0, replaceSummary.Updated);
        Assert.Equal(2, replaceSummary.Total);
        Assert.DoesNotContain(target, p => p.Name == "KeepMe");
    }

    [Fact]
    public void ExportConfig_StripsApiKeysByDefault_AndIncludesWhenRequested()
    {
        var payload = CreateSampleConfig();

        var safeJson = ConfigTransferCodec.ExportConfig(payload, includeApiKeys: false);
        Assert.DoesNotContain("sk-secret-primary", safeJson);
        Assert.DoesNotContain("sk-secret-fallback", safeJson);

        var unsafeJson = ConfigTransferCodec.ExportConfig(payload, includeApiKeys: true);
        Assert.Contains("sk-secret-primary", unsafeJson);
        Assert.Contains("sk-secret-fallback", unsafeJson);
    }

    [Fact]
    public void Config_ExportAndImport_RoundTripsAllFieldsAndPreservesMissingSecrets()
    {
        var original = CreateSampleConfig();
        var json = ConfigTransferCodec.ExportConfig(original, includeApiKeys: false);

        var result = ConfigTransferCodec.ImportConfig(json);
        Assert.True(result.Success);
        Assert.NotNull(result.Value);

        var imported = result.Value!;
        Assert.True(imported.Enabled);
        Assert.True(imported.PreviewBeforeSend);
        Assert.False(imported.PreserveEmoticonsInEnhance);
        Assert.Equal(ProcessingMode.Enhance, imported.DefaultMode);
        Assert.Equal(PlayerGender.Male, imported.SpeakerGender);
        Assert.Equal("Portuguese (BR)", imported.SourceLanguage);
        Assert.Equal("Japanese", imported.TargetLanguage);
        Assert.Equal("Sprout", imported.ActiveStylePresetName);
        Assert.Null(imported.ApiKey);
        Assert.Null(imported.FallbackApiKey);
        Assert.Equal("deepseek/deepseek-v4-flash", imported.Model);
        Assert.Equal(256, imported.MaxTokens);
        Assert.Equal(ReasoningEffortMode.None, imported.ReasoningEffort);
        Assert.Equal(12, imported.ContextMessageCount);
        Assert.True(imported.ChannelRules.ContainsKey(ChatChannel.Party));
        Assert.Equal(ProcessingMode.GrammarFix, imported.ChannelRules[ChatChannel.Party].ModeOverride);
        Assert.Single(imported.StylePresets);
        Assert.Single(imported.Glossary);
    }

    [Fact]
    public void ImportConfig_AcceptsRawPascalCaseConfigAndClampsBounds()
    {
        var raw = """
            {
              "Enabled": true,
              "DefaultMode": 2,
              "ApiBaseUrl": "https://api.example.com/v1",
              "ApiKey": "   ",
              "Model": "test-model",
              "Temperature": 9.5,
              "TimeoutSeconds": 999,
              "MaxTokens": 99999,
              "ReasoningEffort": 1,
              "ContextMessageCount": -5,
              "LogRetentionDays": 0,
              "ActiveStylePresetName": "MissingPreset",
              "StylePresets": [{ "Name": "Real", "Instructions": "Do real stuff." }],
              "ChannelRules": {
                "Party": { "Enabled": true, "TargetLanguageOverride": "Japanese", "ModeOverride": 0, "StylePresetOverride": "" }
              }
            }
            """;

        var result = ConfigTransferCodec.ImportConfig(raw);
        Assert.True(result.Success);
        var cfg = result.Value!;
        Assert.Equal(ProcessingMode.Enhance, cfg.DefaultMode);
        Assert.Null(cfg.ApiKey);
        Assert.Equal(1.0, cfg.Temperature);
        Assert.Equal(45, cfg.TimeoutSeconds);
        Assert.Equal(4096, cfg.MaxTokens);
        Assert.Equal(ReasoningEffortMode.None, cfg.ReasoningEffort);
        Assert.Equal(0, cfg.ContextMessageCount);
        Assert.Equal(1, cfg.LogRetentionDays);
        Assert.Equal(string.Empty, cfg.ActiveStylePresetName);
        Assert.Equal(ProcessingMode.Translate, cfg.ChannelRules[ChatChannel.Party].ModeOverride);
    }

    [Fact]
    public void Import_RejectsMismatchedFormatFutureVersionAndInvalidJson()
    {
        var configJson = ConfigTransferCodec.ExportConfig(CreateSampleConfig());
        var presetsJson = ConfigTransferCodec.ExportStylePresets(
        [
            new StylePreset { Name = "A", Instructions = "B" }
        ]);

        var wrongForPresets = ConfigTransferCodec.ImportStylePresets(configJson);
        Assert.False(wrongForPresets.Success);
        Assert.Contains("Import Config", wrongForPresets.ErrorMessage);

        var wrongForConfig = ConfigTransferCodec.ImportConfig(presetsJson);
        Assert.False(wrongForConfig.Success);
        Assert.Contains("Import Presets", wrongForConfig.ErrorMessage);

        var futureConfig = """{ "format": "madtranslate.config", "version": 99, "config": {} }""";
        Assert.False(ConfigTransferCodec.ImportConfig(futureConfig).Success);

        var futurePresets = """{ "format": "madtranslate.presets", "version": 99, "presets": [] }""";
        Assert.False(ConfigTransferCodec.ImportStylePresets(futurePresets).Success);

        Assert.False(ConfigTransferCodec.ImportConfig("{not json").Success);
        Assert.False(ConfigTransferCodec.ImportStylePresets("").Success);
    }

    [Fact]
    public void Import_AcceptsLegacyTcheTranslateFormatIds()
    {
        var legacyPresets = """
            {
              "format": "tchetranslate.presets",
              "version": 1,
              "presets": [{ "name": "Sprout", "instructions": "Friendly." }]
            }
            """;
        var presetsResult = ConfigTransferCodec.ImportStylePresets(legacyPresets);
        Assert.True(presetsResult.Success);
        Assert.Single(presetsResult.Value!);

        var legacyConfig = """
            {
              "format": "tchetranslate.config",
              "version": 1,
              "config": { "targetLanguage": "Japanese", "model": "test-model" }
            }
            """;
        var configResult = ConfigTransferCodec.ImportConfig(legacyConfig);
        Assert.True(configResult.Success);
        Assert.Equal("Japanese", configResult.Value!.TargetLanguage);
    }

    private static ConfigTransferPayload CreateSampleConfig() => new()
    {
        Enabled = true,
        PreviewBeforeSend = true,
        PreserveEmoticonsInEnhance = false,
        DefaultMode = ProcessingMode.Enhance,
        SpeakerGender = PlayerGender.Male,
        SourceLanguage = "Portuguese (BR)",
        TargetLanguage = "Japanese",
        ActiveStylePresetName = "Sprout",
        ApiBaseUrl = "https://api.nano-gpt.com/api/v1",
        ApiKey = "sk-secret-primary",
        Model = "deepseek/deepseek-v4-flash",
        Temperature = 0.2,
        TimeoutSeconds = 15,
        MaxTokens = 256,
        ReasoningEffort = ReasoningEffortMode.None,
        EnableFallbackProvider = true,
        FallbackApiBaseUrl = "http://localhost:11434/v1",
        FallbackApiKey = "sk-secret-fallback",
        FallbackModel = "qwen2.5:7b",
        ContextMessageCount = 12,
        CustomSystemInstructions = "Keep tone playful.",
        StylePresets =
        [
            new StylePreset { Name = "Sprout", Instructions = "Be friendly and curious." }
        ],
        Glossary =
        [
            new GlossaryEntry { Term = "puxa tudo", Translation = "pull wall-to-wall" }
        ],
        ChannelRules = new Dictionary<ChatChannel, ChannelRule>
        {
            [ChatChannel.Party] = new ChannelRule
            {
                Enabled = true,
                ModeOverride = ProcessingMode.GrammarFix,
                TargetLanguageOverride = "English"
            }
        }
    };
}
