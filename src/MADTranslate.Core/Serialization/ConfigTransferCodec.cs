using System.Text.Json;
using System.Text.Json.Serialization;
using MADTranslate.Core.Models;
using MADTranslate.Core.Providers;

namespace MADTranslate.Core.Serialization;

/// <summary>
/// Result of parsing an imported presets or configuration JSON payload.
/// </summary>
public sealed record ImportResult<T>(
    bool Success,
    T? Value,
    string? ErrorMessage = null,
    int SkippedCount = 0);

/// <summary>
/// Summary returned after merging or replacing style presets.
/// </summary>
public sealed record PresetMergeSummary(int Added, int Updated, int Total);

/// <summary>
/// Versioned envelope used when exporting/importing style presets.
/// </summary>
public sealed class StylePresetsEnvelope
{
    public string Format { get; set; } = ConfigTransferCodec.PresetsFormatId;
    public int Version { get; set; } = ConfigTransferCodec.PresetsFormatVersion;
    public List<StylePreset> Presets { get; set; } = new();
}

/// <summary>
/// Versioned envelope used when exporting/importing a full plugin configuration.
/// </summary>
public sealed class ConfigTransferEnvelope
{
    public string Format { get; set; } = ConfigTransferCodec.ConfigFormatId;
    public int Version { get; set; } = ConfigTransferCodec.ConfigFormatVersion;
    public ConfigTransferPayload Config { get; set; } = new();
}

/// <summary>
/// Portable snapshot of MADTranslate settings (decoupled from Dalamud's <c>IPluginConfiguration</c>).
/// Null <see cref="ApiKey"/> or <see cref="FallbackApiKey"/> means "preserve existing secret on import".
/// </summary>
public sealed class ConfigTransferPayload
{
    public bool Enabled { get; set; }
    public ProcessingMode DefaultMode { get; set; } = ProcessingMode.Translate;
    public PlayerGender SpeakerGender { get; set; } = PlayerGender.Unspecified;
    public string SourceLanguage { get; set; } = "Auto";
    public string TargetLanguage { get; set; } = "English";
    public string ActiveStylePresetName { get; set; } = string.Empty;
    public string BypassPrefix { get; set; } = "!raw ";
    public bool SkipTrivialMessages { get; set; } = true;
    public bool AutoSplitLongMessages { get; set; }
    public bool TranslateEmotes { get; set; }
    public bool ShowLocalPreview { get; set; } = true;
    public bool PreviewBeforeSend { get; set; }
    public bool ShowDtrBar { get; set; } = true;
    public bool NormalizeForFfxivFont { get; set; } = true;
    public bool PreserveEmoticonsInEnhance { get; set; } = true;

    public string ApiBaseUrl { get; set; } = "https://api.openai.com/v1";
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "gpt-4o-mini";
    public double Temperature { get; set; } = 0.15;
    public int TimeoutSeconds { get; set; } = 15;
    public int MaxTokens { get; set; }
    public ReasoningEffortMode ReasoningEffort { get; set; } = ReasoningEffortMode.Default;

    public bool EnableFallbackProvider { get; set; }
    public string FallbackApiBaseUrl { get; set; } = "http://localhost:11434/v1";
    public string? FallbackApiKey { get; set; }
    public string FallbackModel { get; set; } = "qwen2.5:7b";
    public bool FallbackSendOriginalOnError { get; set; }

    public int ContextMessageCount { get; set; } = 6;
    public string CustomSystemInstructions { get; set; } = string.Empty;

    public List<StylePreset> StylePresets { get; set; } = new();
    public List<GlossaryEntry> Glossary { get; set; } = new();
    public Dictionary<ChatChannel, ChannelRule> ChannelRules { get; set; } = new();

    public bool EnableFileLogging { get; set; } = true;
    public bool LogMessageContents { get; set; }
    public int LogRetentionDays { get; set; } = 7;
}

/// <summary>
/// Pure-C# serializer, validator, and merger for exporting/importing style presets and full configurations.
/// API keys are stripped by default on export and preserved when omitted or blank on import.
/// </summary>
public static class ConfigTransferCodec
{
    public const string PresetsFormatId = "madtranslate.presets";
    public const string LegacyPresetsFormatId = "tchetranslate.presets";
    public const int PresetsFormatVersion = 1;

    public const string ConfigFormatId = "madtranslate.config";
    public const string LegacyConfigFormatId = "tchetranslate.config";
    public const int ConfigFormatVersion = 1;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string ExportStylePresets(IEnumerable<StylePreset> presets)
    {
        ArgumentNullException.ThrowIfNull(presets);

        var (sanitized, _) = SanitizePresets(presets);
        var envelope = new StylePresetsEnvelope
        {
            Format = PresetsFormatId,
            Version = PresetsFormatVersion,
            Presets = sanitized
        };

        return JsonSerializer.Serialize(envelope, WriteOptions);
    }

    public static ImportResult<IReadOnlyList<StylePreset>> ImportStylePresets(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new ImportResult<IReadOnlyList<StylePreset>>(false, null, "Clipboard or input JSON is empty.");
        }

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });

            var root = doc.RootElement;
            List<StylePreset>? rawPresets = null;

            if (root.ValueKind == JsonValueKind.Array)
            {
                rawPresets = JsonSerializer.Deserialize<List<StylePreset>>(root.GetRawText(), ReadOptions);
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                if (TryGetStringProperty(root, "format", out var format))
                {
                    if (IsConfigFormat(format))
                    {
                        return new ImportResult<IReadOnlyList<StylePreset>>(
                            false,
                            null,
                            "This JSON is a full config backup. Use Import Config in the General tab instead.");
                    }

                    if (!IsPresetsFormat(format))
                    {
                        return new ImportResult<IReadOnlyList<StylePreset>>(
                            false,
                            null,
                            $"Unrecognized format '{format}'. Expected '{PresetsFormatId}'.");
                    }

                    if (TryGetIntProperty(root, "version", out var version) && version > PresetsFormatVersion)
                    {
                        return new ImportResult<IReadOnlyList<StylePreset>>(
                            false,
                            null,
                            $"Unsupported presets format version (v{version}). Update MADTranslate before importing.");
                    }
                }

                if (TryGetPropertyIgnoreCase(root, "presets", out var presetsElement) &&
                    presetsElement.ValueKind == JsonValueKind.Array)
                {
                    rawPresets = JsonSerializer.Deserialize<List<StylePreset>>(presetsElement.GetRawText(), ReadOptions);
                }
                else if (TryGetPropertyIgnoreCase(root, "name", out _) &&
                         TryGetPropertyIgnoreCase(root, "instructions", out _))
                {
                    var single = JsonSerializer.Deserialize<StylePreset>(root.GetRawText(), ReadOptions);
                    if (single is not null)
                    {
                        rawPresets = [single];
                    }
                }
            }

            if (rawPresets is null)
            {
                return new ImportResult<IReadOnlyList<StylePreset>>(
                    false,
                    null,
                    "Could not find a presets list in the JSON.");
            }

            var (sanitized, skipped) = SanitizePresets(rawPresets);
            if (sanitized.Count == 0)
            {
                return new ImportResult<IReadOnlyList<StylePreset>>(
                    false,
                    null,
                    "No valid style presets found (each preset needs a non-empty name and instructions).",
                    skipped);
            }

            return new ImportResult<IReadOnlyList<StylePreset>>(true, sanitized, null, skipped);
        }
        catch (JsonException ex)
        {
            return new ImportResult<IReadOnlyList<StylePreset>>(false, null, $"Invalid JSON: {ex.Message}");
        }
    }

    public static PresetMergeSummary MergeStylePresets(
        List<StylePreset> target,
        IReadOnlyList<StylePreset> imported,
        bool replaceAll)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(imported);

        if (replaceAll)
        {
            target.Clear();
            foreach (var preset in imported)
            {
                target.Add(new StylePreset
                {
                    Name = preset.Name.Trim(),
                    Instructions = preset.Instructions.Trim()
                });
            }

            return new PresetMergeSummary(target.Count, 0, target.Count);
        }

        var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < target.Count; i++)
        {
            var key = target[i].Name.Trim();
            if (key.Length > 0)
            {
                indexByName.TryAdd(key, i);
            }
        }

        var added = 0;
        var updated = 0;

        foreach (var preset in imported)
        {
            var name = preset.Name.Trim();
            var instructions = preset.Instructions.Trim();
            if (name.Length == 0 || instructions.Length == 0)
            {
                continue;
            }

            if (indexByName.TryGetValue(name, out var existingIdx))
            {
                target[existingIdx].Name = name;
                target[existingIdx].Instructions = instructions;
                updated++;
            }
            else
            {
                indexByName[name] = target.Count;
                target.Add(new StylePreset
                {
                    Name = name,
                    Instructions = instructions
                });
                added++;
            }
        }

        return new PresetMergeSummary(added, updated, target.Count);
    }

    public static string ExportConfig(ConfigTransferPayload payload, bool includeApiKeys = false)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var sanitized = SanitizeConfig(payload, includeApiKeys);
        var envelope = new ConfigTransferEnvelope
        {
            Format = ConfigFormatId,
            Version = ConfigFormatVersion,
            Config = sanitized
        };

        return JsonSerializer.Serialize(envelope, WriteOptions);
    }

    public static ImportResult<ConfigTransferPayload> ImportConfig(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new ImportResult<ConfigTransferPayload>(false, null, "Clipboard or input JSON is empty.");
        }

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });

            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new ImportResult<ConfigTransferPayload>(false, null, "Config JSON must be an object.");
            }

            JsonElement configElement;
            if (TryGetStringProperty(root, "format", out var format))
            {
                if (IsPresetsFormat(format))
                {
                    return new ImportResult<ConfigTransferPayload>(
                        false,
                        null,
                        "This JSON contains Style Presets. Use Import Presets in the Prompt & Styles tab instead.");
                }

                if (!IsConfigFormat(format))
                {
                    return new ImportResult<ConfigTransferPayload>(
                        false,
                        null,
                        $"Unrecognized format '{format}'. Expected '{ConfigFormatId}'.");
                }

                if (TryGetIntProperty(root, "version", out var version) && version > ConfigFormatVersion)
                {
                    return new ImportResult<ConfigTransferPayload>(
                        false,
                        null,
                        $"Unsupported config format version (v{version}). Update MADTranslate before importing.");
                }

                if (!TryGetPropertyIgnoreCase(root, "config", out configElement) ||
                    configElement.ValueKind != JsonValueKind.Object)
                {
                    return new ImportResult<ConfigTransferPayload>(
                        false,
                        null,
                        "Config envelope is missing its 'config' object.");
                }
            }
            else if (TryGetPropertyIgnoreCase(root, "config", out var nestedConfig) &&
                     nestedConfig.ValueKind == JsonValueKind.Object)
            {
                configElement = nestedConfig;
            }
            else
            {
                if (TryGetPropertyIgnoreCase(root, "presets", out _) &&
                    !TryGetPropertyIgnoreCase(root, "apiBaseUrl", out _) &&
                    !TryGetPropertyIgnoreCase(root, "targetLanguage", out _))
                {
                    return new ImportResult<ConfigTransferPayload>(
                        false,
                        null,
                        "This JSON looks like a Style Presets file. Use Import Presets in the Prompt & Styles tab instead.");
                }

                configElement = root;
            }

            var parsed = JsonSerializer.Deserialize<ConfigTransferPayload>(configElement.GetRawText(), ReadOptions);
            if (parsed is null)
            {
                return new ImportResult<ConfigTransferPayload>(false, null, "Failed to read configuration data.");
            }

            var sanitized = SanitizeConfig(parsed, includeApiKeys: true);
            return new ImportResult<ConfigTransferPayload>(true, sanitized);
        }
        catch (JsonException ex)
        {
            return new ImportResult<ConfigTransferPayload>(false, null, $"Invalid JSON: {ex.Message}");
        }
    }

    private static (List<StylePreset> Presets, int Skipped) SanitizePresets(IEnumerable<StylePreset> presets)
    {
        var result = new List<StylePreset>();
        var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var skipped = 0;

        foreach (var item in presets)
        {
            var name = item?.Name?.Trim() ?? string.Empty;
            var instructions = item?.Instructions?.Trim() ?? string.Empty;
            if (name.Length == 0 || instructions.Length == 0)
            {
                skipped++;
                continue;
            }

            if (indexByName.TryGetValue(name, out var existingIdx))
            {
                result[existingIdx] = new StylePreset { Name = name, Instructions = instructions };
            }
            else
            {
                indexByName[name] = result.Count;
                result.Add(new StylePreset { Name = name, Instructions = instructions });
            }
        }

        return (result, skipped);
    }

    private static ConfigTransferPayload SanitizeConfig(ConfigTransferPayload source, bool includeApiKeys)
    {
        var (presets, _) = SanitizePresets(source.StylePresets ?? []);

        var glossary = new List<GlossaryEntry>();
        var seenTerms = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in source.Glossary ?? [])
        {
            var term = entry?.Term?.Trim() ?? string.Empty;
            var translation = entry?.Translation?.Trim() ?? string.Empty;
            if (term.Length == 0 || translation.Length == 0)
            {
                continue;
            }

            if (seenTerms.TryGetValue(term, out var existingIdx))
            {
                glossary[existingIdx] = new GlossaryEntry { Term = term, Translation = translation };
            }
            else
            {
                seenTerms[term] = glossary.Count;
                glossary.Add(new GlossaryEntry { Term = term, Translation = translation });
            }
        }

        var channelRules = new Dictionary<ChatChannel, ChannelRule>();
        foreach (var (channel, rule) in source.ChannelRules ?? [])
        {
            if (rule is null)
            {
                continue;
            }

            channelRules[channel] = new ChannelRule
            {
                Enabled = rule.Enabled,
                TargetLanguageOverride = rule.TargetLanguageOverride?.Trim() ?? string.Empty,
                ModeOverride = Enum.IsDefined(rule.ModeOverride ?? ProcessingMode.Translate) ? rule.ModeOverride : null,
                StylePresetOverride = rule.StylePresetOverride?.Trim() ?? string.Empty
            };
        }

        var activeStyle = source.ActiveStylePresetName?.Trim() ?? string.Empty;
        if (activeStyle.Length > 0 &&
            !presets.Exists(p => p.Name.Equals(activeStyle, StringComparison.OrdinalIgnoreCase)))
        {
            activeStyle = string.Empty;
        }

        var primaryKey = includeApiKeys && !string.IsNullOrWhiteSpace(source.ApiKey)
            ? source.ApiKey.Trim()
            : null;
        var fallbackKey = includeApiKeys && !string.IsNullOrWhiteSpace(source.FallbackApiKey)
            ? source.FallbackApiKey.Trim()
            : null;

        return new ConfigTransferPayload
        {
            Enabled = source.Enabled,
            DefaultMode = Enum.IsDefined(source.DefaultMode) ? source.DefaultMode : ProcessingMode.Translate,
            SpeakerGender = Enum.IsDefined(source.SpeakerGender) ? source.SpeakerGender : PlayerGender.Unspecified,
            SourceLanguage = string.IsNullOrWhiteSpace(source.SourceLanguage) ? "Auto" : source.SourceLanguage.Trim(),
            TargetLanguage = string.IsNullOrWhiteSpace(source.TargetLanguage) ? "English" : source.TargetLanguage.Trim(),
            ActiveStylePresetName = activeStyle,
            BypassPrefix = source.BypassPrefix ?? "!raw ",
            SkipTrivialMessages = source.SkipTrivialMessages,
            AutoSplitLongMessages = source.AutoSplitLongMessages,
            TranslateEmotes = source.TranslateEmotes,
            ShowLocalPreview = source.ShowLocalPreview,
            PreviewBeforeSend = source.PreviewBeforeSend,
            ShowDtrBar = source.ShowDtrBar,
            NormalizeForFfxivFont = source.NormalizeForFfxivFont,
            PreserveEmoticonsInEnhance = source.PreserveEmoticonsInEnhance,
            ApiBaseUrl = string.IsNullOrWhiteSpace(source.ApiBaseUrl) ? "https://api.openai.com/v1" : source.ApiBaseUrl.Trim(),
            ApiKey = primaryKey,
            Model = string.IsNullOrWhiteSpace(source.Model) ? "gpt-4o-mini" : source.Model.Trim(),
            Temperature = Math.Round(Math.Clamp(source.Temperature, 0.0, 1.0), 2),
            TimeoutSeconds = Math.Clamp(source.TimeoutSeconds, 2, 45),
            MaxTokens = Math.Clamp(source.MaxTokens, 0, 4096),
            ReasoningEffort = Enum.IsDefined(source.ReasoningEffort) ? source.ReasoningEffort : ReasoningEffortMode.Default,
            EnableFallbackProvider = source.EnableFallbackProvider,
            FallbackApiBaseUrl = string.IsNullOrWhiteSpace(source.FallbackApiBaseUrl) ? "http://localhost:11434/v1" : source.FallbackApiBaseUrl.Trim(),
            FallbackApiKey = fallbackKey,
            FallbackModel = string.IsNullOrWhiteSpace(source.FallbackModel) ? "qwen2.5:7b" : source.FallbackModel.Trim(),
            FallbackSendOriginalOnError = source.FallbackSendOriginalOnError,
            ContextMessageCount = Math.Clamp(source.ContextMessageCount, 0, 80),
            CustomSystemInstructions = source.CustomSystemInstructions ?? string.Empty,
            StylePresets = presets,
            Glossary = glossary,
            ChannelRules = channelRules,
            EnableFileLogging = source.EnableFileLogging,
            LogMessageContents = source.LogMessageContents,
            LogRetentionDays = Math.Clamp(source.LogRetentionDays, 1, 30)
        };
    }

    private static bool IsPresetsFormat(string format) =>
        format.Equals(PresetsFormatId, StringComparison.OrdinalIgnoreCase) ||
        format.Equals(LegacyPresetsFormatId, StringComparison.OrdinalIgnoreCase);

    private static bool IsConfigFormat(string format) =>
        format.Equals(ConfigFormatId, StringComparison.OrdinalIgnoreCase) ||
        format.Equals(LegacyConfigFormatId, StringComparison.OrdinalIgnoreCase);

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static bool TryGetStringProperty(JsonElement obj, string name, out string value)
    {
        if (TryGetPropertyIgnoreCase(obj, name, out var elem) && elem.ValueKind == JsonValueKind.String)
        {
            value = elem.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryGetIntProperty(JsonElement obj, string name, out int value)
    {
        if (TryGetPropertyIgnoreCase(obj, name, out var elem) && elem.ValueKind == JsonValueKind.Number && elem.TryGetInt32(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}
