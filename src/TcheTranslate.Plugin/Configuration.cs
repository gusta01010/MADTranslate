using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using TcheTranslate.Core.Models;

namespace TcheTranslate.Plugin;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 2;

    /// <summary>
    /// Master switch for automatic outgoing chat translation (Player -> World).
    /// </summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Source language name or ISO code (e.g., "Portuguese (BR)", "Auto").
    /// </summary>
    public string SourceLanguage { get; set; } = "Auto";

    /// <summary>
    /// Default target language name or ISO code (e.g., "English", "Japanese").
    /// </summary>
    public string TargetLanguage { get; set; } = "English";

    /// <summary>
    /// Prefix to bypass translation for a single message (e.g., "!raw o/").
    /// </summary>
    public string BypassPrefix { get; set; } = "!raw ";

    /// <summary>
    /// Whether to translate /em and /emote commands.
    /// </summary>
    public bool TranslateEmotes { get; set; } = false;

    /// <summary>
    /// Prints a local-only echo showing original -> translated text and latency.
    /// </summary>
    public bool ShowLocalPreview { get; set; } = true;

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
    /// Number of recent outbound messages per channel sent as LLM context (0 disables context).
    /// </summary>
    public int ContextMessageCount { get; set; } = 4;

    /// <summary>
    /// Optional additional instructions appended to the FFXIV system prompt.
    /// </summary>
    public string CustomSystemInstructions { get; set; } = string.Empty;

    /// <summary>
    /// User-defined FFXIV glossary mappings (Term -> Preferred Translation).
    /// </summary>
    public List<GlossaryEntry> Glossary { get; set; } = new();

    /// <summary>
    /// Per-channel enable/disable and optional target language overrides.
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

    public string ResolveTargetLanguage(ChatChannel channel)
    {
        if (ChannelRules.TryGetValue(channel, out var rule) &&
            !string.IsNullOrWhiteSpace(rule.TargetLanguageOverride))
        {
            return rule.TargetLanguageOverride.Trim();
        }

        return TargetLanguage;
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
}
