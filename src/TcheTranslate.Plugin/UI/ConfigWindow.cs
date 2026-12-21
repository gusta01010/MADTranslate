using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using TcheTranslate.Core.Context;
using TcheTranslate.Core.Logging;
using TcheTranslate.Core.Models;
using TcheTranslate.Core.Parsing;
using TcheTranslate.Core.Services;
using TcheTranslate.Core.Tokens;
using TcheTranslate.Plugin.Services;

namespace TcheTranslate.Plugin.UI;

public sealed class ConfigWindow : Window
{
    private static readonly ChatChannel[] ConfigurableChannels =
    [
        ChatChannel.Say,
        ChatChannel.Party,
        ChatChannel.Alliance,
        ChatChannel.FreeCompany,
        ChatChannel.Shout,
        ChatChannel.Yell,
        ChatChannel.Tell,
        ChatChannel.Reply,
        ChatChannel.NoviceNetwork,
        ChatChannel.Emote,
        ChatChannel.Linkshell1,
        ChatChannel.Linkshell2,
        ChatChannel.Linkshell3,
        ChatChannel.Linkshell4,
        ChatChannel.Linkshell5,
        ChatChannel.Linkshell6,
        ChatChannel.Linkshell7,
        ChatChannel.Linkshell8,
        ChatChannel.CrossWorldLinkshell1,
        ChatChannel.CrossWorldLinkshell2,
        ChatChannel.CrossWorldLinkshell3,
        ChatChannel.CrossWorldLinkshell4,
        ChatChannel.CrossWorldLinkshell5,
        ChatChannel.CrossWorldLinkshell6,
        ChatChannel.CrossWorldLinkshell7,
        ChatChannel.CrossWorldLinkshell8
    ];

    private readonly Configuration _config;
    private readonly Action _saveConfig;
    private readonly Func<TranslationService> _getTranslationService;
    private readonly OutboundContextBuffer _contextBuffer;
    private readonly TranslationHistoryBuffer _historyBuffer;
    private readonly DailyFileLogger _fileLogger;
    private readonly TextMacroMasker _macroMasker = new();

    private string _testInput = "puxa tudo <se.1>, estou pronto!";
    private string _testStatus = string.Empty;
    private bool _isTesting;

    private string _newGlossaryTerm = string.Empty;
    private string _newGlossaryTranslation = string.Empty;

    public ConfigWindow(
        Configuration config,
        Action saveConfig,
        Func<TranslationService> getTranslationService,
        OutboundContextBuffer contextBuffer,
        TranslationHistoryBuffer historyBuffer,
        DailyFileLogger fileLogger)
        : base("TcheTranslate Settings###TcheTranslateConfig")
    {
        _config = config;
        _saveConfig = saveConfig;
        _getTranslationService = getTranslationService;
        _contextBuffer = contextBuffer;
        _historyBuffer = historyBuffer;
        _fileLogger = fileLogger;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(580, 500),
            MaximumSize = new Vector2(1100, 860)
        };
    }

    public override void Draw()
    {
        var changed = false;

        if (ImGui.BeginTabBar("TcheTranslateTabs"))
        {
            if (ImGui.BeginTabItem("General"))
            {
                changed |= DrawGeneralTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Channels"))
            {
                changed |= DrawChannelsTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Providers"))
            {
                changed |= DrawProvidersTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Prompt & Glossary"))
            {
                changed |= DrawPromptGlossaryTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("History & Logs"))
            {
                changed |= DrawHistoryLogsTab();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        if (changed)
        {
            _saveConfig();
        }
    }

    private bool DrawGeneralTab()
    {
        var changed = false;

        var enabled = _config.Enabled;
        if (ImGui.Checkbox("Enable Outgoing Auto-Translation (Player -> World)", ref enabled))
        {
            _config.Enabled = enabled;
            changed = true;
        }

        var showDtr = _config.ShowDtrBar;
        if (ImGui.Checkbox("Show quick-toggle badge in Server Info Bar (DtrBar)", ref showDtr))
        {
            _config.ShowDtrBar = showDtr;
            changed = true;
        }

        var showPreview = _config.ShowLocalPreview;
        if (ImGui.Checkbox("Show local translation preview in chat log", ref showPreview))
        {
            _config.ShowLocalPreview = showPreview;
            changed = true;
        }

        var fontSafe = _config.NormalizeForFfxivFont;
        if (ImGui.Checkbox("Normalize unsupported FFXIV font characters (e.g. ĉ -> c, smart quotes)", ref fontSafe))
        {
            _config.NormalizeForFfxivFont = fontSafe;
            changed = true;
        }

        var fallbackOriginal = _config.FallbackSendOriginalOnError;
        if (ImGui.Checkbox("Send original text if LLM fails (off = notify locally only)", ref fallbackOriginal))
        {
            _config.FallbackSendOriginalOnError = fallbackOriginal;
            changed = true;
        }

        ImGui.Separator();

        var sourceLang = _config.SourceLanguage;
        if (ImGui.InputText("Source Language", ref sourceLang, 64))
        {
            _config.SourceLanguage = sourceLang;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        var targetLang = _config.TargetLanguage;
        if (ImGui.InputText("Default Target Language", ref targetLang, 64))
        {
            _config.TargetLanguage = targetLang;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        var bypassPrefix = _config.BypassPrefix;
        if (ImGui.InputText("Bypass Prefix", ref bypassPrefix, 32))
        {
            _config.BypassPrefix = bypassPrefix;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        ImGui.TextDisabled("Tip: Prefix any message with the bypass prefix (e.g., !raw o/ or /p !raw o/) to send untranslated.");
        ImGui.TextDisabled("FFXIV text macros (<t>, <pos>, <se.1>) and clickable links (items, auto-translate) are preserved automatically.");

        return changed;
    }

    private bool DrawChannelsTab()
    {
        var changed = false;

        ImGui.TextWrapped("Configure which outbound chat channels are translated and optionally override the target language per channel (leave blank to use Default Target Language).");

        if (ImGui.Button("Enable All Standard"))
        {
            foreach (var ch in ConfigurableChannels)
            {
                var rule = _config.GetOrCreateChannelRule(ch);
                rule.Enabled = ch != ChatChannel.Emote;
            }
            _config.TranslateEmotes = false;
            changed = true;
        }
        ImGui.SameLine();
        if (ImGui.Button("Disable All"))
        {
            foreach (var ch in ConfigurableChannels)
            {
                var rule = _config.GetOrCreateChannelRule(ch);
                rule.Enabled = false;
            }
            _config.TranslateEmotes = false;
            changed = true;
        }
        ImGui.SameLine();
        if (ImGui.Button("Clear Language Overrides"))
        {
            foreach (var ch in ConfigurableChannels)
            {
                var rule = _config.GetOrCreateChannelRule(ch);
                rule.TargetLanguageOverride = string.Empty;
            }
            changed = true;
        }

        ImGui.Separator();

        if (ImGui.BeginTable("ChannelRulesTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(0, 340)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Channel", ImGuiTableColumnFlags.WidthFixed, 170);
            ImGui.TableSetupColumn("Enabled", ImGuiTableColumnFlags.WidthFixed, 70);
            ImGui.TableSetupColumn("Target Language Override", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();

            foreach (var ch in ConfigurableChannels)
            {
                var rule = _config.GetOrCreateChannelRule(ch);
                ImGui.TableNextRow();
                ImGui.PushID((int)ch);

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(ch.ToString());

                ImGui.TableNextColumn();
                var chEnabled = rule.Enabled;
                if (ImGui.Checkbox("##enabled", ref chEnabled))
                {
                    rule.Enabled = chEnabled;
                    if (ch == ChatChannel.Emote)
                    {
                        _config.TranslateEmotes = chEnabled;
                    }
                    changed = true;
                }

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                var overrideLang = rule.TargetLanguageOverride;
                if (ImGui.InputTextWithHint("##lang", $"(Default: {_config.TargetLanguage})", ref overrideLang, 64))
                {
                    rule.TargetLanguageOverride = overrideLang;
                }
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    changed = true;
                }

                ImGui.PopID();
            }

            ImGui.EndTable();
        }

        return changed;
    }

    private bool DrawProvidersTab()
    {
        var changed = false;

        ImGui.TextUnformatted("Primary OpenAI-Compatible Endpoint");

        var baseUrl = _config.ApiBaseUrl;
        if (ImGui.InputText("Base URL", ref baseUrl, 256))
        {
            _config.ApiBaseUrl = baseUrl;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        var apiKey = _config.ApiKey;
        if (ImGui.InputText("API Key", ref apiKey, 256, ImGuiInputTextFlags.Password))
        {
            _config.ApiKey = apiKey;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        var model = _config.Model;
        if (ImGui.InputText("Model", ref model, 128))
        {
            _config.Model = model;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        var temp = (float)_config.Temperature;
        if (ImGui.SliderFloat("Temperature", ref temp, 0.0f, 1.0f, "%.2f"))
        {
            _config.Temperature = Math.Round(temp, 2);
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        var timeout = _config.TimeoutSeconds;
        if (ImGui.SliderInt("Timeout (seconds)", ref timeout, 2, 45))
        {
            _config.TimeoutSeconds = timeout;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        ImGui.Separator();
        var enableFallback = _config.EnableFallbackProvider;
        if (ImGui.Checkbox("Enable Auto-Failover Fallback Provider (e.g. local Ollama / secondary API)", ref enableFallback))
        {
            _config.EnableFallbackProvider = enableFallback;
            changed = true;
        }

        if (_config.EnableFallbackProvider)
        {
            var fbUrl = _config.FallbackApiBaseUrl;
            if (ImGui.InputText("Fallback Base URL", ref fbUrl, 256))
            {
                _config.FallbackApiBaseUrl = fbUrl;
            }
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                changed = true;
            }

            var fbKey = _config.FallbackApiKey;
            if (ImGui.InputText("Fallback API Key", ref fbKey, 256, ImGuiInputTextFlags.Password))
            {
                _config.FallbackApiKey = fbKey;
            }
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                changed = true;
            }

            var fbModel = _config.FallbackModel;
            if (ImGui.InputText("Fallback Model", ref fbModel, 128))
            {
                _config.FallbackModel = fbModel;
            }
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                changed = true;
            }
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Connection Test");
        ImGui.InputText("Sample Text", ref _testInput, 256);

        ImGui.BeginDisabled(_isTesting);
        if (ImGui.Button(_isTesting ? "Testing..." : "Test Translation"))
        {
            RunConnectionTest();
        }
        ImGui.EndDisabled();

        if (!string.IsNullOrEmpty(_testStatus))
        {
            ImGui.TextWrapped(_testStatus);
        }

        return changed;
    }

    private bool DrawPromptGlossaryTab()
    {
        var changed = false;

        var ctxCount = _config.ContextMessageCount;
        if (ImGui.SliderInt("Rolling Context Messages (per channel)", ref ctxCount, 0, 10))
        {
            _config.ContextMessageCount = ctxCount;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        ImGui.SameLine();
        if (ImGui.Button("Clear Context"))
        {
            _contextBuffer.Clear();
        }

        var customPrompt = _config.CustomSystemInstructions;
        if (ImGui.InputTextMultiline("Custom Prompt Instructions", ref customPrompt, 1024, new Vector2(-1, 75)))
        {
            _config.CustomSystemInstructions = customPrompt;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Custom FFXIV Glossary");
        ImGui.SameLine();
        if (ImGui.Button("Load FFXIV Presets"))
        {
            AddPresetGlossaryEntries();
            changed = true;
        }

        ImGui.SetNextItemWidth(170);
        ImGui.InputTextWithHint("##newTerm", "Term (e.g. puxa tudo)", ref _newGlossaryTerm, 64);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220);
        ImGui.InputTextWithHint("##newTrans", "Translation (e.g. pull wall-to-wall)", ref _newGlossaryTranslation, 128);
        ImGui.SameLine();
        if (ImGui.Button("Add") &&
            !string.IsNullOrWhiteSpace(_newGlossaryTerm) &&
            !string.IsNullOrWhiteSpace(_newGlossaryTranslation))
        {
            _config.Glossary.Add(new GlossaryEntry
            {
                Term = _newGlossaryTerm.Trim(),
                Translation = _newGlossaryTranslation.Trim()
            });
            _newGlossaryTerm = string.Empty;
            _newGlossaryTranslation = string.Empty;
            changed = true;
        }

        if (ImGui.BeginTable("GlossaryTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(0, 200)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Term", ImGuiTableColumnFlags.WidthFixed, 170);
            ImGui.TableSetupColumn("Preferred Translation", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthFixed, 65);
            ImGui.TableHeadersRow();

            var removeIdx = -1;
            for (var i = 0; i < _config.Glossary.Count; i++)
            {
                var entry = _config.Glossary[i];
                ImGui.TableNextRow();
                ImGui.PushID(i);

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                var term = entry.Term;
                if (ImGui.InputText("##term", ref term, 64))
                {
                    entry.Term = term;
                }
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    changed = true;
                }

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                var translation = entry.Translation;
                if (ImGui.InputText("##trans", ref translation, 128))
                {
                    entry.Translation = translation;
                }
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    changed = true;
                }

                ImGui.TableNextColumn();
                if (ImGui.Button("Delete"))
                {
                    removeIdx = i;
                }

                ImGui.PopID();
            }

            if (removeIdx >= 0)
            {
                _config.Glossary.RemoveAt(removeIdx);
                changed = true;
            }

            ImGui.EndTable();
        }

        return changed;
    }

    private bool DrawHistoryLogsTab()
    {
        var changed = false;

        ImGui.TextUnformatted("Daily File Logging");

        var enableFileLogging = _config.EnableFileLogging;
        if (ImGui.Checkbox("Enable daily file logging", ref enableFileLogging))
        {
            _config.EnableFileLogging = enableFileLogging;
            changed = true;
        }

        var logContents = _config.LogMessageContents;
        if (ImGui.Checkbox("Include chat message text in logs (off = metadata only)", ref logContents))
        {
            _config.LogMessageContents = logContents;
            changed = true;
        }

        var retentionDays = _config.LogRetentionDays;
        if (ImGui.SliderInt("Log retention (days)", ref retentionDays, 1, 30))
        {
            _config.LogRetentionDays = retentionDays;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        ImGui.TextWrapped($"Log folder: {_fileLogger.LogDirectory}");
        if (ImGui.Button("Open Log Folder"))
        {
            OpenLogFolder();
        }
        ImGui.SameLine();
        if (ImGui.Button("Clear History"))
        {
            _historyBuffer.Clear();
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Recent Outbound Translations");

        var entries = _historyBuffer.Snapshot();
        if (ImGui.BeginTable("HistoryTable", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY, new Vector2(0, 210)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed, 68);
            ImGui.TableSetupColumn("Channel", ImGuiTableColumnFlags.WidthFixed, 85);
            ImGui.TableSetupColumn("Latency", ImGuiTableColumnFlags.WidthFixed, 75);
            ImGui.TableSetupColumn("Original", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Translated / Error", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();

            for (var i = 0; i < entries.Count; i++)
            {
                var item = entries[i];
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(item.Timestamp.ToString("HH:mm:ss"));

                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{item.Channel}");

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(item.Success ? $"{item.LatencyMs}ms" : "ERROR");

                ImGui.TableNextColumn();
                ImGui.TextWrapped(item.OriginalText);

                ImGui.TableNextColumn();
                ImGui.TextWrapped(item.Success ? item.TranslatedText : (item.ErrorMessage ?? "Unknown error"));
            }

            ImGui.EndTable();
        }

        return changed;
    }

    private void AddPresetGlossaryEntries()
    {
        var presets = new (string Term, string Translation)[]
        {
            ("puxa tudo", "pull wall-to-wall"),
            ("TB", "tankbuster"),
            ("stack", "stack"),
            ("spread", "spread"),
            ("LB3", "LB3"),
            ("PF", "Party Finder"),
            ("MT", "MT"),
            ("OT", "OT")
        };

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in _config.Glossary)
        {
            existing.Add(e.Term.Trim());
        }

        foreach (var (term, translation) in presets)
        {
            if (existing.Add(term))
            {
                _config.Glossary.Add(new GlossaryEntry { Term = term, Translation = translation });
            }
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(_fileLogger.LogDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _fileLogger.LogDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "Failed to open log folder.");
            _fileLogger.Error("UI", "Failed to open log folder.", ex);
        }
    }

    private void RunConnectionTest()
    {
        _isTesting = true;
        _testStatus = "Sending test request...";
        var sample = _testInput;

        _ = Task.Run(async () =>
        {
            try
            {
                var service = _getTranslationService();
                var macroMask = _macroMasker.Mask(sample);
                var result = await service.TranslateAsync(new TranslationRequest(
                    Text: macroMask.MaskedText,
                    SourceLanguage: _config.SourceLanguage,
                    TargetLanguage: _config.TargetLanguage,
                    Channel: ChatChannel.Party)).ConfigureAwait(false);

                var label = $"{result.LatencyMs}ms";
                if (result.Success)
                {
                    var restored = _macroMasker.Restore(result.TranslatedText, macroMask.Tokens);
                    var finalOutput = _config.NormalizeForFfxivFont
                        ? Utf8ChatSanitizer.NormalizeForFfxivFont(restored)
                        : restored;

                    _testStatus = $"OK ({result.ProviderId} -> {_config.TargetLanguage}, {label}): {finalOutput}";
                    _fileLogger.Info(
                        "Test",
                        _config.LogMessageContents
                            ? $"Connection test OK ({result.ProviderId}, ->{_config.TargetLanguage}, {label}): \"{sample}\" -> \"{finalOutput}\""
                            : $"Connection test OK ({result.ProviderId}, ->{_config.TargetLanguage}, {label}).");
                }
                else
                {
                    _testStatus = $"Error ({result.ProviderId}, {result.LatencyMs}ms): {result.ErrorMessage}";
                    _fileLogger.Warn("Test", $"Connection test failed ({result.ProviderId}, {result.LatencyMs}ms): {result.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                _testStatus = $"Exception: {ex.Message}";
                _fileLogger.Error("Test", "Connection test threw an exception.", ex);
            }
            finally
            {
                _isTesting = false;
            }
        });
    }
}
