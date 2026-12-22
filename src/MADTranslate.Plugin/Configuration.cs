using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using MADTranslate.Core.Models;
using MADTranslate.Core.Providers;
using MADTranslate.Core.Serialization;

namespace MADTranslate.Plugin;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 3;

    /// <summary>
    /// Master switch for automatic outgoing chat processing (Player -> World).
    /// </summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Global default processing mode (Translate vs. GrammarFix "Grammarly Mode").
    /// </summary>
    public ProcessingMode DefaultMode { get; set; } = ProcessingMode.Translate;

    /// <summary>
    /// Optional speaker gender hint for grammatical agreement in gendered languages.
    /// </summary>
    public PlayerGender SpeakerGender { get; set; } = PlayerGender.Unspecified;

    /// <summary>
    /// Source language name or ISO code (e.g., "Portuguese (BR)", "Auto").
    /// </summary>
    public string SourceLanguage { get; set; } = "Auto";

    /// <summary>
    /// Default target language name or ISO code (e.g., "English", "Japanese").
    /// </summary>
    public string TargetLanguage { get; set; } = "English";

    /// <summary>
    /// Active global style preset name (empty = none).
    /// </summary>
    public string ActiveStylePresetName { get; set; } = string.Empty;

    /// <summary>
    /// Prefix to bypass translation for a single message (e.g., "!raw o/").
    /// </summary>
    public string BypassPrefix { get; set; } = "!raw ";

    /// <summary>
    /// Skips LLM calls (0 ms) for universal shorthand, laughter, emoticons, numbers, and punctuation-only messages.
    /// </summary>
    public bool SkipTrivialMessages { get; set; } = true;

    /// <summary>
    /// When enabled, splits long plain-text translated messages (>500 UTF-8 bytes) across multiple chat lines.
    /// </summary>
    public bool AutoSplitLongMessages { get; set; } = false;

    /// <summary>
    /// Whether to translate /em and /emote commands.
    /// </summary>
    public bool TranslateEmotes { get; set; } = false;

    /// <summary>
    /// Prints a local-only echo showing original -> translated text and latency.
    /// </summary>
    public bool ShowLocalPreview { get; set; } = true;

    /// <summary>
    /// When enabled, holds completed outbound drafts in a compact floating preview bar
    /// so the player can review, edit, cancel, or regenerate before sending.
    /// </summary>
    public bool PreviewBeforeSend { get; set; } = false;

    /// <summary>
    /// Shows the compact quick-toggle badge in the FFXIV Server Info Bar (DtrBar).
    /// </summary>
    public bool ShowDtrBar { get; set; } = true;

    /// <summary>
    /// Normalizes characters missing from FFXIV's built-in font (e.g. Esperanto ĉ/ĵ, Polish ł, smart quotes)
    /// into clean renderable equivalents while preserving Latin-1 (PT/ES/FR/DE) and Japanese/CJK.
    /// </summary>
    public bool NormalizeForFfxivFont { get; set; } = true;

    /// <summary>
    /// When enabled, deterministically masks emoticons (e.g. :D, :&gt;, &gt;.&lt;) in Enhance mode so they are kept verbatim.
    /// Turn off to let personas adapt or drop emoticons to match character voice.
    /// </summary>
    public bool PreserveEmoticonsInEnhance { get; set; } = true;

    /// <summary>
    /// OpenAI-compatible base URL (e.g., "https://api.openai.com/v1" or "http://localhost:11434/v1").
    /// </summary>
    public string ApiBaseUrl { get; set; } = "https://api.openai.com/v1";

    /// <summary>
    /// API key for the OpenAI-compatible endpoint.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Model identifier (e.g., "gpt-4o-mini", "llama-3.1-8b-instant", "qwen2.5:7b").
    /// </summary>
    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>
    /// Sampling temperature for LLM translations (lower = more deterministic).
    /// </summary>
    public double Temperature { get; set; } = 0.15;

    /// <summary>
    /// Request timeout in seconds.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Optional <c>max_tokens</c> limit sent to OpenAI-compatible endpoints (0 = omit and use provider default).
    /// </summary>
    public int MaxTokens { get; set; } = 0;

    /// <summary>
    /// Optional <c>reasoning_effort</c> hint (Default omits the field; None sends "none" to disable thinking where supported).
    /// </summary>
    public ReasoningEffortMode ReasoningEffort { get; set; } = ReasoningEffortMode.Default;

    /// <summary>
    /// Enables EchoXIV-style automatic failover to a secondary OpenAI-compatible endpoint (e.g. local Ollama).
    /// </summary>
    public bool EnableFallbackProvider { get; set; } = false;

    public string FallbackApiBaseUrl { get; set; } = "http://localhost:11434/v1";

    public string FallbackApiKey { get; set; } = string.Empty;

    public string FallbackModel { get; set; } = "qwen2.5:7b";

    /// <summary>
    /// If true, sends the original untranslated message when translation fails; otherwise notifies locally only.
    /// </summary>
    public bool FallbackSendOriginalOnError { get; set; } = false;

    /// <summary>
    /// Number of recent same-channel chat messages sent as LLM context (0 disables context, max 20).
    /// </summary>
    public int ContextMessageCount { get; set; } = 6;

    /// <summary>
    /// Optional additional instructions appended to the FFXIV system prompt.
    /// </summary>
    public string CustomSystemInstructions { get; set; } = string.Empty;

    /// <summary>
    /// User-defined writing style / persona presets injected into the LLM system prompt.
    /// </summary>
    public List<StylePreset> StylePresets { get; set; } = new();

    /// <summary>
    /// User-defined FFXIV glossary mappings (Term -> Preferred Translation).
    /// </summary>
    public List<GlossaryEntry> Glossary { get; set; } = new();

    /// <summary>
    /// Per-channel enable/disable and optional mode/language/style overrides.
    /// </summary>
    public Dictionary<ChatChannel, ChannelRule> ChannelRules { get; set; } = new();

    /// <summary>
    /// Writes plugin diagnostics to daily rotating log files inside the plugin config directory.
    /// </summary>
    public bool EnableFileLogging { get; set; } = true;

    /// <summary>
    /// If true, includes raw and translated chat text in the log file (off by default for privacy).
    /// </summary>
    public bool LogMessageContents { get; set; } = false;

    /// <summary>
    /// Number of days to keep daily log files before automatic cleanup.
    /// </summary>
    public int LogRetentionDays { get; set; } = 7;

    public ChannelRule GetOrCreateChannelRule(ChatChannel channel)
    {
        if (!ChannelRules.TryGetValue(channel, out var rule))
        {
            rule = new ChannelRule
            {
                Enabled = channel != ChatChannel.Emote || TranslateEmotes
            };
            ChannelRules[channel] = rule;
        }

        return rule;
    }

    public bool IsChannelEnabled(ChatChannel channel)
    {
        if (channel == ChatChannel.Emote && !ChannelRules.ContainsKey(ChatChannel.Emote))
        {
            return TranslateEmotes;
        }

        return !ChannelRules.TryGetValue(channel, out var rule) || rule.Enabled;
    }

    public ProcessingMode ResolveMode(ChatChannel channel)
    {
        if (ChannelRules.TryGetValue(channel, out var rule) && rule.ModeOverride.HasValue)
        {
            return rule.ModeOverride.Value;
        }

        return DefaultMode;
    }

    public string ResolveTargetLanguage(ChatChannel channel)
    {
        if (ChannelRules.TryGetValue(channel, out var rule) &&
            !string.IsNullOrWhiteSpace(rule.TargetLanguageOverride))
        {
            return rule.TargetLanguageOverride.Trim();
        }

        return TargetLanguage;
    }

    public string ResolveStylePresetName(ChatChannel channel)
    {
        if (ChannelRules.TryGetValue(channel, out var rule) &&
            !string.IsNullOrWhiteSpace(rule.StylePresetOverride))
        {
            return rule.StylePresetOverride.Trim();
        }

        return ActiveStylePresetName.Trim();
    }

    public string? ResolveStyleInstructions(ChatChannel channel)
    {
        if (ResolveMode(channel) == ProcessingMode.GrammarFix)
        {
            return null;
        }

        var presetName = ResolveStylePresetName(channel);
        return FindStylePresetInstructions(presetName);
    }

    public string? FindStylePresetInstructions(string? presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName))
        {
            return null;
        }

        var trimmed = presetName.Trim();
        foreach (var preset in StylePresets)
        {
            if (preset.Name.Trim().Equals(trimmed, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(preset.Instructions))
            {
                return preset.Instructions.Trim();
            }
        }

        return null;
    }

    public Dictionary<string, string> BuildGlossaryDictionary()
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Glossary)
        {
            if (!string.IsNullOrWhiteSpace(entry.Term) && !string.IsNullOrWhiteSpace(entry.Translation))
            {
                dict[entry.Term.Trim()] = entry.Translation.Trim();
            }
        }

        return dict;
    }

    public ConfigTransferPayload ToTransferPayload(bool includeApiKeys)
    {
        var presets = new List<StylePreset>(StylePresets.Count);
        foreach (var preset in StylePresets)
        {
            presets.Add(new StylePreset
            {
                Name = preset.Name,
                Instructions = preset.Instructions
            });
        }

        var glossary = new List<GlossaryEntry>(Glossary.Count);
        foreach (var entry in Glossary)
        {
            glossary.Add(new GlossaryEntry
            {
                Term = entry.Term,
                Translation = entry.Translation
            });
        }

        var rules = new Dictionary<ChatChannel, ChannelRule>(ChannelRules.Count);
        foreach (var (channel, rule) in ChannelRules)
        {
            rules[channel] = new ChannelRule
            {
                Enabled = rule.Enabled,
                TargetLanguageOverride = rule.TargetLanguageOverride,
                ModeOverride = rule.ModeOverride,
                StylePresetOverride = rule.StylePresetOverride
            };
        }

        return new ConfigTransferPayload
        {
            Enabled = Enabled,
            DefaultMode = DefaultMode,
            SpeakerGender = SpeakerGender,
            SourceLanguage = SourceLanguage,
            TargetLanguage = TargetLanguage,
            ActiveStylePresetName = ActiveStylePresetName,
            BypassPrefix = BypassPrefix,
            SkipTrivialMessages = SkipTrivialMessages,
            AutoSplitLongMessages = AutoSplitLongMessages,
            TranslateEmotes = TranslateEmotes,
            ShowLocalPreview = ShowLocalPreview,
            PreviewBeforeSend = PreviewBeforeSend,
            ShowDtrBar = ShowDtrBar,
            NormalizeForFfxivFont = NormalizeForFfxivFont,
            PreserveEmoticonsInEnhance = PreserveEmoticonsInEnhance,
            ApiBaseUrl = ApiBaseUrl,
            ApiKey = includeApiKeys ? ApiKey : null,
            Model = Model,
            Temperature = Temperature,
            TimeoutSeconds = TimeoutSeconds,
            MaxTokens = MaxTokens,
            ReasoningEffort = ReasoningEffort,
            EnableFallbackProvider = EnableFallbackProvider,
            FallbackApiBaseUrl = FallbackApiBaseUrl,
            FallbackApiKey = includeApiKeys ? FallbackApiKey : null,
            FallbackModel = FallbackModel,
            FallbackSendOriginalOnError = FallbackSendOriginalOnError,
            ContextMessageCount = ContextMessageCount,
            CustomSystemInstructions = CustomSystemInstructions,
            StylePresets = presets,
            Glossary = glossary,
            ChannelRules = rules,
            EnableFileLogging = EnableFileLogging,
            LogMessageContents = LogMessageContents,
            LogRetentionDays = LogRetentionDays
        };
    }

    public void ApplyTransferPayload(ConfigTransferPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        Enabled = payload.Enabled;
        DefaultMode = payload.DefaultMode;
        SpeakerGender = payload.SpeakerGender;
        SourceLanguage = payload.SourceLanguage;
        TargetLanguage = payload.TargetLanguage;
        ActiveStylePresetName = payload.ActiveStylePresetName;
        BypassPrefix = payload.BypassPrefix;
        SkipTrivialMessages = payload.SkipTrivialMessages;
        AutoSplitLongMessages = payload.AutoSplitLongMessages;
        TranslateEmotes = payload.TranslateEmotes;
        ShowLocalPreview = payload.ShowLocalPreview;
        PreviewBeforeSend = payload.PreviewBeforeSend;
        ShowDtrBar = payload.ShowDtrBar;
        NormalizeForFfxivFont = payload.NormalizeForFfxivFont;
        PreserveEmoticonsInEnhance = payload.PreserveEmoticonsInEnhance;
        ApiBaseUrl = payload.ApiBaseUrl;
        if (!string.IsNullOrWhiteSpace(payload.ApiKey))
        {
            ApiKey = payload.ApiKey;
        }
        Model = payload.Model;
        Temperature = payload.Temperature;
        TimeoutSeconds = payload.TimeoutSeconds;
        MaxTokens = payload.MaxTokens;
        ReasoningEffort = payload.ReasoningEffort;
        EnableFallbackProvider = payload.EnableFallbackProvider;
        FallbackApiBaseUrl = payload.FallbackApiBaseUrl;
        if (!string.IsNullOrWhiteSpace(payload.FallbackApiKey))
        {
            FallbackApiKey = payload.FallbackApiKey;
        }
        FallbackModel = payload.FallbackModel;
        FallbackSendOriginalOnError = payload.FallbackSendOriginalOnError;
        ContextMessageCount = payload.ContextMessageCount;
        CustomSystemInstructions = payload.CustomSystemInstructions;

        StylePresets.Clear();
        foreach (var preset in payload.StylePresets)
        {
            StylePresets.Add(new StylePreset
            {
                Name = preset.Name,
                Instructions = preset.Instructions
            });
        }

        Glossary.Clear();
        foreach (var entry in payload.Glossary)
        {
            Glossary.Add(new GlossaryEntry
            {
                Term = entry.Term,
                Translation = entry.Translation
            });
        }

        ChannelRules.Clear();
        foreach (var (channel, rule) in payload.ChannelRules)
        {
            ChannelRules[channel] = new ChannelRule
            {
                Enabled = rule.Enabled,
                TargetLanguageOverride = rule.TargetLanguageOverride,
                ModeOverride = rule.ModeOverride,
                StylePresetOverride = rule.StylePresetOverride
            };
        }

        EnableFileLogging = payload.EnableFileLogging;
        LogMessageContents = payload.LogMessageContents;
        LogRetentionDays = payload.LogRetentionDays;
    }
}
