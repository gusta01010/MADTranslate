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

    private static readonly string[] GlobalModeLabels =
    [
        "Translate",
        "Grammar Fix Only (same language, faithful)",
        "Enhance / Style (same language + persona)"
    ];
    private static readonly string[] OverrideModeLabels = ["Default", "Translate", "Grammar Fix", "Enhance"];

    private readonly Configuration _config;
    private readonly Action _saveConfig;
    private readonly Func<TranslationService> _getTranslationService;
    private readonly ChannelChatContextBuffer _chatContextBuffer;
    private readonly TranslationHistoryBuffer _historyBuffer;
    private readonly DailyFileLogger _fileLogger;
    private readonly TextMacroMasker _macroMasker = new();

    private string _testInput = "puxa tudo <se.1>, estou pronto!";
    private string _testStatus = string.Empty;
    private bool _isTesting;

    private string _newGlossaryTerm = string.Empty;
    private string _newGlossaryTranslation = string.Empty;

    private string _newStyleName = string.Empty;
    private string _newStyleInstructions = string.Empty;

    public ConfigWindow(
        Configuration config,
        Action saveConfig,
        Func<TranslationService> getTranslationService,
        ChannelChatContextBuffer chatContextBuffer,
        TranslationHistoryBuffer historyBuffer,
        DailyFileLogger fileLogger)
        : base("TcheTranslate Settings###TcheTranslateConfig")
    {
        _config = config;
        _saveConfig = saveConfig;
        _getTranslationService = getTranslationService;
        _chatContextBuffer = chatContextBuffer;
        _historyBuffer = historyBuffer;
        _fileLogger = fileLogger;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(680, 520),
            MaximumSize = new Vector2(1240, 880)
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

            if (ImGui.BeginTabItem("Prompt & Styles"))
            {
                changed |= DrawPromptStylesTab();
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
        if (ImGui.Checkbox("Enable Outgoing Processing (Player -> World)", ref enabled))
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
        if (ImGui.Checkbox("Show local preview in chat log", ref showPreview))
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

        var skipTrivial = _config.SkipTrivialMessages;
        if (ImGui.Checkbox("Skip trivial chat instantly (o/, gg, tyfp, lol, emoticons, numbers)", ref skipTrivial))
        {
            _config.SkipTrivialMessages = skipTrivial;
            changed = true;
        }

        var autoSplit = _config.AutoSplitLongMessages;
        if (ImGui.Checkbox("Auto-split long plain-text messages (>500 UTF-8 bytes) across lines", ref autoSplit))
        {
            _config.AutoSplitLongMessages = autoSplit;
            changed = true;
        }

        var fallbackOriginal = _config.FallbackSendOriginalOnError;
        if (ImGui.Checkbox("Send original text if LLM fails (off = notify locally only)", ref fallbackOriginal))
        {
            _config.FallbackSendOriginalOnError = fallbackOriginal;
            changed = true;
        }

        ImGui.Separator();

        var modeIdx = (int)_config.DefaultMode;
        if (ImGui.Combo("Default Mode", ref modeIdx, GlobalModeLabels, GlobalModeLabels.Length))
        {
            _config.DefaultMode = (ProcessingMode)modeIdx;
            changed = true;
        }

        if (_config.DefaultMode != ProcessingMode.GrammarFix)
        {
            var styleOptions = BuildStyleOptionList();
            var currentStyleIdx = FindStyleOptionIndex(styleOptions, _config.ActiveStylePresetName);
            if (ImGui.Combo("Active Style Preset", ref currentStyleIdx, styleOptions, styleOptions.Length))
            {
                _config.ActiveStylePresetName = currentStyleIdx == 0 ? string.Empty : styleOptions[currentStyleIdx];
                changed = true;
            }
        }
        else
        {
            ImGui.TextDisabled("Active Style Preset: (ignored in Grammar Fix mode — stays faithful to your wording)");
        }

        if (_config.DefaultMode == ProcessingMode.Translate)
        {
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
        }
        else
        {
            var hint = _config.DefaultMode == ProcessingMode.Enhance
                ? "Enhance mode rewrites and polishes text in the same language using your Style Preset."
                : "Grammar Fix mode automatically detects and corrects text in the same language.";
            ImGui.TextDisabled(hint);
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

        ImGui.TextDisabled("Commands: /tche | on | off | toggle | lang <target> | mode translate|grammar|enhance | style <name|none>");
        ImGui.TextDisabled("Tip: Prefix any message with the bypass prefix (e.g., !raw o/ or /p !raw o/) to send untranslated.");

        return changed;
    }

    private bool DrawChannelsTab()
    {
        var changed = false;

        ImGui.TextWrapped("Configure per-channel outbound toggle, mode (Translate vs. Grammar Fix), target language, and style preset overrides.");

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
        if (ImGui.Button("Clear All Overrides"))
        {
            foreach (var ch in ConfigurableChannels)
            {
                var rule = _config.GetOrCreateChannelRule(ch);
                rule.TargetLanguageOverride = string.Empty;
                rule.ModeOverride = null;
                rule.StylePresetOverride = string.Empty;
            }
            changed = true;
        }

        ImGui.Separator();

        var styleOptions = BuildStyleOptionList("(Default)");

        if (ImGui.BeginTable("ChannelRulesTable", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY, new Vector2(0, 350)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Channel", ImGuiTableColumnFlags.WidthFixed, 155);
            ImGui.TableSetupColumn("On", ImGuiTableColumnFlags.WidthFixed, 38);
            ImGui.TableSetupColumn("Mode", ImGuiTableColumnFlags.WidthFixed, 110);
            ImGui.TableSetupColumn("Target Language", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Style Preset", ImGuiTableColumnFlags.WidthFixed, 145);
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
                var overrideModeIdx = rule.ModeOverride switch
                {
                    ProcessingMode.Translate => 1,
                    ProcessingMode.GrammarFix => 2,
                    ProcessingMode.Enhance => 3,
                    _ => 0
                };
                if (ImGui.Combo("##mode", ref overrideModeIdx, OverrideModeLabels, OverrideModeLabels.Length))
                {
                    rule.ModeOverride = overrideModeIdx switch
                    {
                        1 => ProcessingMode.Translate,
                        2 => ProcessingMode.GrammarFix,
                        3 => ProcessingMode.Enhance,
                        _ => null
                    };
                    changed = true;
                }

                ImGui.TableNextColumn();
                var effectiveMode = rule.ModeOverride ?? _config.DefaultMode;
                if (effectiveMode != ProcessingMode.Translate)
                {
                    ImGui.TextDisabled("(Same language)");
                }
                else
                {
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
                }

                ImGui.TableNextColumn();
                if (effectiveMode == ProcessingMode.GrammarFix)
                {
                    ImGui.TextDisabled("(Ignored)");
                }
                else
                {
                    ImGui.SetNextItemWidth(-1);
                    var styleIdx = FindStyleOptionIndex(styleOptions, rule.StylePresetOverride);
                    if (ImGui.Combo("##style", ref styleIdx, styleOptions, styleOptions.Length))
                    {
                        rule.StylePresetOverride = styleIdx == 0 ? string.Empty : styleOptions[styleIdx];
                        changed = true;
                    }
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
        ImGui.TextUnformatted("Connection Test (uses current Default Mode & Active Style Preset)");
        ImGui.InputText("Sample Text", ref _testInput, 256);

        ImGui.BeginDisabled(_isTesting);
        if (ImGui.Button(_isTesting ? "Testing..." : "Test Request"))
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

    private bool DrawPromptStylesTab()
    {
        var changed = false;

        var ctxCount = _config.ContextMessageCount;
        if (ImGui.SliderInt("Same-Channel Chat Context (0-20 msgs)", ref ctxCount, 0, 20))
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
            _chatContextBuffer.Clear();
        }
        ImGui.TextDisabled($"Buffered: {_chatContextBuffer.GetSummary()} (read-only in-memory per channel; never logged or translated inbound).");

        var customPrompt = _config.CustomSystemInstructions;
        if (ImGui.InputTextMultiline("Custom Prompt Instructions", ref customPrompt, 1024, new Vector2(-1, 60)))
        {
            _config.CustomSystemInstructions = customPrompt;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Custom Style Presets (Personas)");
        ImGui.SameLine();
        if (ImGui.Button("Load Default Presets"))
        {
            AddDefaultStylePresets();
            changed = true;
        }

        ImGui.SetNextItemWidth(160);
        ImGui.InputTextWithHint("##newStyleName", "Name (e.g. Raid Callout)", ref _newStyleName, 48);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(320);
        ImGui.InputTextWithHint("##newStyleInstr", "Style instructions injected into the prompt...", ref _newStyleInstructions, 512);
        ImGui.SameLine();
        if (ImGui.Button("Add Style") &&
            !string.IsNullOrWhiteSpace(_newStyleName) &&
            !string.IsNullOrWhiteSpace(_newStyleInstructions))
        {
            _config.StylePresets.Add(new StylePreset
            {
                Name = _newStyleName.Trim(),
                Instructions = _newStyleInstructions.Trim()
            });
            _newStyleName = string.Empty;
            _newStyleInstructions = string.Empty;
            changed = true;
        }

        if (ImGui.BeginTable("StylePresetsTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(0, 145)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, 145);
            ImGui.TableSetupColumn("Instructions", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthFixed, 110);
            ImGui.TableHeadersRow();

            var removeStyleIdx = -1;
            for (var i = 0; i < _config.StylePresets.Count; i++)
            {
                var preset = _config.StylePresets[i];
                var isActive = preset.Name.Equals(_config.ActiveStylePresetName, StringComparison.OrdinalIgnoreCase);

                ImGui.TableNextRow();
                ImGui.PushID($"style_{i}");

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                var name = preset.Name;
                if (ImGui.InputText("##sname", ref name, 48))
                {
                    if (isActive)
                    {
                        _config.ActiveStylePresetName = name;
                    }
                    preset.Name = name;
                }
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    changed = true;
                }

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                var instr = preset.Instructions;
                if (ImGui.InputText("##sinstr", ref instr, 512))
                {
                    preset.Instructions = instr;
                }
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    changed = true;
                }

                ImGui.TableNextColumn();
                if (ImGui.Button(isActive ? "Active" : "Use"))
                {
                    _config.ActiveStylePresetName = isActive ? string.Empty : preset.Name;
                    changed = true;
                }
                ImGui.SameLine();
                if (ImGui.Button("Del"))
                {
                    if (isActive)
                    {
                        _config.ActiveStylePresetName = string.Empty;
                    }
                    removeStyleIdx = i;
                }

                ImGui.PopID();
            }

            if (removeStyleIdx >= 0)
            {
                _config.StylePresets.RemoveAt(removeStyleIdx);
                changed = true;
            }

            ImGui.EndTable();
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

        if (ImGui.BeginTable("GlossaryTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(0, 145)))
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
                ImGui.PushID($"gloss_{i}");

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
        ImGui.TextUnformatted("Recent Outbound Messages");

        var entries = _historyBuffer.Snapshot();
        if (ImGui.BeginTable("HistoryTable", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY, new Vector2(0, 220)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed, 68);
            ImGui.TableSetupColumn("Channel", ImGuiTableColumnFlags.WidthFixed, 85);
            ImGui.TableSetupColumn("Mode", ImGuiTableColumnFlags.WidthFixed, 60);
            ImGui.TableSetupColumn("Latency", ImGuiTableColumnFlags.WidthFixed, 65);
            ImGui.TableSetupColumn("Original", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Output / Error", ImGuiTableColumnFlags.WidthStretch);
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
                var modeCell = item.Mode switch
                {
                    ProcessingMode.GrammarFix => "GRAM",
                    ProcessingMode.Enhance => "ENH",
                    _ => "TL"
                };
                ImGui.TextUnformatted(modeCell);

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

    private string[] BuildStyleOptionList(string noneLabel = "(None)")
    {
        var list = new string[_config.StylePresets.Count + 1];
        list[0] = noneLabel;
        for (var i = 0; i < _config.StylePresets.Count; i++)
        {
            list[i + 1] = _config.StylePresets[i].Name;
        }
        return list;
    }

    private static int FindStyleOptionIndex(string[] options, string? presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName))
        {
            return 0;
        }

        for (var i = 1; i < options.Length; i++)
        {
            if (options[i].Equals(presetName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return 0;
    }

    private void AddDefaultStylePresets()
    {
        var defaults = new (string Name, string Instructions)[]
        {
            ("Casual Gamer", "Write in relaxed, friendly, everyday MMO gamer chat. Keep it short and natural."),
            ("Raid Callout", "Be ultra-concise, direct, and easy to scan quickly during combat mechanics."),
            ("Polite / Formal", "Use polite, respectful phrasing suitable for meeting new players or JP Data Centers (e.g., desu/masu in Japanese)."),
            ("Archaic RP", "Use refined, slightly archaic fantasy roleplay wording fitting Eorzea while keeping meaning clear.")
        };

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _config.StylePresets)
        {
            existing.Add(p.Name.Trim());
        }

        foreach (var (name, instructions) in defaults)
        {
            if (existing.Add(name))
            {
                _config.StylePresets.Add(new StylePreset { Name = name, Instructions = instructions });
            }
        }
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
        var mode = _config.DefaultMode;
        var styleName = mode == ProcessingMode.GrammarFix ? string.Empty : _config.ActiveStylePresetName;
        var styleInstructions = mode == ProcessingMode.GrammarFix
            ? null
            : _config.FindStylePresetInstructions(styleName);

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
                    Channel: ChatChannel.Party,
                    Mode: mode,
                    StyleInstructions: styleInstructions)).ConfigureAwait(false);

                var label = $"{result.LatencyMs}ms";
                var modeLabel = mode switch
                {
                    ProcessingMode.GrammarFix => "GRAM",
                    ProcessingMode.Enhance => "ENH",
                    _ => $"->{_config.TargetLanguage}"
                };
                if (result.Success)
                {
                    var restored = _macroMasker.Restore(result.TranslatedText, macroMask.Tokens);
                    var finalOutput = _config.NormalizeForFfxivFont
                        ? Utf8ChatSanitizer.NormalizeForFfxivFont(restored)
                        : restored;

                    _testStatus = $"OK ({result.ProviderId}, {modeLabel}, {label}): {finalOutput}";
                    _fileLogger.Info(
                        "Test",
                        _config.LogMessageContents
                            ? $"Connection test OK ({result.ProviderId}, {modeLabel}, {label}): \"{sample}\" -> \"{finalOutput}\""
                            : $"Connection test OK ({result.ProviderId}, {modeLabel}, {label}).");
                }
                else
                {
                    _testStatus = $"Error ({result.ProviderId}, {modeLabel}, {result.LatencyMs}ms): {result.ErrorMessage}";
                    _fileLogger.Warn("Test", $"Connection test failed ({result.ProviderId}, {modeLabel}, {result.LatencyMs}ms): {result.ErrorMessage}");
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
