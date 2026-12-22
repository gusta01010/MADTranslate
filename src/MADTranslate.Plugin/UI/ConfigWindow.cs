using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using MADTranslate.Core.Context;
using MADTranslate.Core.Logging;
using MADTranslate.Core.Models;
using MADTranslate.Core.Parsing;
using MADTranslate.Core.Providers;
using MADTranslate.Core.Serialization;
using MADTranslate.Core.Services;
using MADTranslate.Core.Tokens;
using MADTranslate.Plugin.Services;

namespace MADTranslate.Plugin.UI;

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
    private static readonly string[] ReasoningEffortLabels =
    [
        "Default (provider decides)",
        "None (disable thinking)",
        "Minimal",
        "Low"
    ];
    private static readonly string[] SpeakerGenderLabels =
    [
        "Unspecified (default)",
        "Male",
        "Female",
        "Neutral"
    ];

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

    private bool _includeApiKeysOnExport;
    private string _configTransferStatus = string.Empty;
    private bool _configTransferIsError;
    private bool _openImportConfigModal;
    private string _configImportText = string.Empty;
    private ImportResult<ConfigTransferPayload>? _configImportPreview;

    private string _presetTransferStatus = string.Empty;
    private bool _presetTransferIsError;
    private bool _openImportPresetsModal;
    private bool _presetImportReplaceAll;
    private string _presetImportText = string.Empty;
    private ImportResult<IReadOnlyList<StylePreset>>? _presetImportPreview;

    public ConfigWindow(
        Configuration config,
        Action saveConfig,
        Func<TranslationService> getTranslationService,
        ChannelChatContextBuffer chatContextBuffer,
        TranslationHistoryBuffer historyBuffer,
        DailyFileLogger fileLogger)
        : base("MADTranslate Settings###MADTranslateConfig")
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

        if (ImGui.BeginTabBar("MADTranslateTabs"))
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

        if (DrawImportConfigModal())
        {
            _saveConfig();
        }

        if (DrawImportPresetsModal())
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
        ImGui.SameLine(310);
        var showDtr = _config.ShowDtrBar;
        if (ImGui.Checkbox("Show DtrBar quick-toggle badge", ref showDtr))
        {
            _config.ShowDtrBar = showDtr;
            changed = true;
        }

        var previewBeforeSend = _config.PreviewBeforeSend;
        if (ImGui.Checkbox("Preview before send (edit / regenerate)", ref previewBeforeSend))
        {
            _config.PreviewBeforeSend = previewBeforeSend;
            changed = true;
        }
        ImGui.SameLine(310);
        var showPreview = _config.ShowLocalPreview;
        if (ImGui.Checkbox("Show local preview in chat log", ref showPreview))
        {
            _config.ShowLocalPreview = showPreview;
            changed = true;
        }

        ImGui.Separator();

        var modeIdx = (int)_config.DefaultMode;
        if (ImGui.Combo("Default Mode", ref modeIdx, GlobalModeLabels, GlobalModeLabels.Length))
        {
            _config.DefaultMode = (ProcessingMode)modeIdx;
            changed = true;
        }

        var genderIdx = (int)_config.SpeakerGender;
        if (ImGui.Combo("Speaker Gender", ref genderIdx, SpeakerGenderLabels, SpeakerGenderLabels.Length))
        {
            _config.SpeakerGender = (PlayerGender)genderIdx;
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

        var sourceLang = _config.SourceLanguage;
        var sourceLabel = _config.DefaultMode == ProcessingMode.Translate
            ? "Source Language"
            : "Language (Auto or lock)";
        if (ImGui.InputText(sourceLabel, ref sourceLang, 64))
        {
            _config.SourceLanguage = sourceLang;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }

        if (_config.DefaultMode == ProcessingMode.Translate)
        {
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
                ? "Leave as Auto to keep your input language, or enter a language (e.g. English, Portuguese) to lock Enhance output."
                : "Leave as Auto to match your input language, or enter a language (e.g. English, Portuguese) to lock Grammar Fix output.";
            ImGui.TextDisabled(hint);
        }

        ImGui.Spacing();
        if (ImGui.CollapsingHeader("Chat Behavior"))
        {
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

            var bypassPrefix = _config.BypassPrefix;
            if (ImGui.InputText("Bypass Prefix", ref bypassPrefix, 32))
            {
                _config.BypassPrefix = bypassPrefix;
            }
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                changed = true;
            }

            ImGui.TextDisabled("Commands: /mad | on | off | toggle | lang <target> | mode translate|grammar|enhance | style <name|none>");
            ImGui.TextDisabled("Tip: Prefix any message with the bypass prefix (e.g., !raw o/ or /p !raw o/) to send untranslated.");
        }

        if (ImGui.CollapsingHeader("Backup & Sharing (Export / Import)"))
        {
            if (ImGui.Button("Export Config"))
            {
                ExportConfigToClipboard();
            }
            ImGui.SameLine();
            if (ImGui.Button("Import Config"))
            {
                _configImportText = ImGui.GetClipboardText() ?? string.Empty;
                _configImportPreview = string.IsNullOrWhiteSpace(_configImportText)
                    ? null
                    : ConfigTransferCodec.ImportConfig(_configImportText);
                _openImportConfigModal = true;
            }
            ImGui.SameLine();
            ImGui.Checkbox("Include API keys on export (unsafe for sharing)", ref _includeApiKeysOnExport);

            if (!string.IsNullOrEmpty(_configTransferStatus))
            {
                ImGui.TextColored(
                    _configTransferIsError ? new Vector4(1f, 0.45f, 0.45f, 1f) : new Vector4(0.55f, 0.9f, 0.55f, 1f),
                    _configTransferStatus);
            }
        }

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

        var maxTokens = _config.MaxTokens;
        if (ImGui.SliderInt("Max Tokens (0 = default)", ref maxTokens, 0, 2048))
        {
            _config.MaxTokens = maxTokens;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            changed = true;
        }
        ImGui.TextDisabled("~256 tokens covers one 500-byte FFXIV chat line (use 512+ for auto-split or reasoning models). Ctrl+Click to type exact value.");

        var reasoningIdx = (int)_config.ReasoningEffort;
        if (ImGui.Combo("Reasoning Effort", ref reasoningIdx, ReasoningEffortLabels, ReasoningEffortLabels.Length))
        {
            _config.ReasoningEffort = (ReasoningEffortMode)reasoningIdx;
            changed = true;
        }
        ImGui.TextDisabled("Set to 'None' to disable thinking on models that support it (NanoGPT, OpenAI, Groq). Use 'Default' or 'Minimal' if a model returns HTTP 400.");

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
        if (ImGui.SliderInt("Recent Chat Context (0-80 msgs)", ref ctxCount, 0, 80))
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
        ImGui.TextDisabled($"Buffered: {_chatContextBuffer.GetSummary()} (unified in-memory buffer; /tell kept private to Tell/Reply; never logged or translated inbound).");

        var preserveEmoticons = _config.PreserveEmoticonsInEnhance;
        if (ImGui.Checkbox("Preserve emoticons verbatim in Enhance mode (off = persona may adapt/drop :D)", ref preserveEmoticons))
        {
            _config.PreserveEmoticonsInEnhance = preserveEmoticons;
            changed = true;
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Custom Prompt Instructions");
        ImGui.SameLine();
        ImGui.TextDisabled("(global — appended to all modes; use Style Presets for per-mode/channel tone)");

        var customPrompt = _config.CustomSystemInstructions;
        if (ImGui.InputTextMultiline("##customPrompt", ref customPrompt, 1024, new Vector2(-1, 60)))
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
        ImGui.SameLine();
        if (ImGui.Button("Export Presets"))
        {
            ExportPresetsToClipboard();
        }
        ImGui.SameLine();
        if (ImGui.Button("Import Presets"))
        {
            _presetImportText = ImGui.GetClipboardText() ?? string.Empty;
            _presetImportReplaceAll = false;
            _presetImportPreview = string.IsNullOrWhiteSpace(_presetImportText)
                ? null
                : ConfigTransferCodec.ImportStylePresets(_presetImportText);
            _openImportPresetsModal = true;
        }

        if (!string.IsNullOrEmpty(_presetTransferStatus))
        {
            ImGui.TextColored(
                _presetTransferIsError ? new Vector4(1f, 0.45f, 0.45f, 1f) : new Vector4(0.55f, 0.9f, 0.55f, 1f),
                _presetTransferStatus);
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

    private void ExportConfigToClipboard()
    {
        try
        {
            var payload = _config.ToTransferPayload(_includeApiKeysOnExport);
            var json = ConfigTransferCodec.ExportConfig(payload, _includeApiKeysOnExport);
            ImGui.SetClipboardText(json);

            _configTransferIsError = false;
            _configTransferStatus = _includeApiKeysOnExport
                ? "Copied full config JSON to clipboard (WARNING: API keys INCLUDED)."
                : "Copied full config JSON to clipboard (API keys excluded).";
            _fileLogger.Info(
                "Config",
                $"Exported config to clipboard (IncludeApiKeys={_includeApiKeysOnExport}, Presets={_config.StylePresets.Count}, Glossary={_config.Glossary.Count}).");
        }
        catch (Exception ex)
        {
            _configTransferIsError = true;
            _configTransferStatus = $"Export failed: {ex.Message}";
            _fileLogger.Error("Config", "Failed to export config to clipboard.", ex);
        }
    }

    private void ExportPresetsToClipboard()
    {
        if (_config.StylePresets.Count == 0)
        {
            _presetTransferIsError = true;
            _presetTransferStatus = "No style presets to export.";
            return;
        }

        try
        {
            var json = ConfigTransferCodec.ExportStylePresets(_config.StylePresets);
            ImGui.SetClipboardText(json);

            _presetTransferIsError = false;
            _presetTransferStatus = $"Copied {_config.StylePresets.Count} style preset(s) to clipboard.";
            _fileLogger.Info("Config", $"Exported {_config.StylePresets.Count} style preset(s) to clipboard.");
        }
        catch (Exception ex)
        {
            _presetTransferIsError = true;
            _presetTransferStatus = $"Export failed: {ex.Message}";
            _fileLogger.Error("Config", "Failed to export style presets to clipboard.", ex);
        }
    }

    private bool DrawImportConfigModal()
    {
        const string modalId = "Import Config###ImportConfigModal";
        if (_openImportConfigModal)
        {
            ImGui.OpenPopup(modalId);
            _openImportConfigModal = false;
        }

        var applied = false;
        if (!ImGui.BeginPopupModal(modalId, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return false;
        }

        ImGui.TextUnformatted("Paste exported MADTranslate config JSON (or a raw MADTranslate.json backup):");
        if (ImGui.Button("Paste from Clipboard"))
        {
            _configImportText = ImGui.GetClipboardText() ?? string.Empty;
            _configImportPreview = ConfigTransferCodec.ImportConfig(_configImportText);
        }
        ImGui.SameLine();
        ImGui.TextDisabled("Empty or omitted API keys preserve your currently saved keys.");

        if (ImGui.InputTextMultiline("##configImportJson", ref _configImportText, 262144, new Vector2(620, 220)))
        {
            _configImportPreview = ConfigTransferCodec.ImportConfig(_configImportText);
        }

        var preview = _configImportPreview;
        if (preview is null)
        {
            ImGui.TextDisabled("Paste JSON above to validate and preview before applying.");
        }
        else if (!preview.Success || preview.Value is null)
        {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), preview.ErrorMessage ?? "Invalid config JSON.");
        }
        else
        {
            var cfg = preview.Value;
            var primaryKeyState = cfg.ApiKey is null ? "preserved" : "replaced";
            var fallbackKeyState = cfg.FallbackApiKey is null ? "preserved" : "replaced";
            ImGui.TextColored(
                new Vector4(0.55f, 0.9f, 0.55f, 1f),
                $"Ready: Mode={cfg.DefaultMode}, Model={cfg.Model}, Target={cfg.TargetLanguage}, Presets={cfg.StylePresets.Count}, Glossary={cfg.Glossary.Count}, Channels={cfg.ChannelRules.Count}");
            ImGui.TextDisabled($"API keys: primary={primaryKeyState}, fallback={fallbackKeyState}. Applying replaces current settings.");
        }

        ImGui.Separator();
        var canApply = preview is { Success: true, Value: not null };
        ImGui.BeginDisabled(!canApply);
        if (ImGui.Button("Apply Config") && preview?.Value is not null)
        {
            var cfg = preview.Value;
            _config.ApplyTransferPayload(cfg);
            _configTransferIsError = false;
            _configTransferStatus = $"Imported config (Model={cfg.Model}, Mode={cfg.DefaultMode}, Presets={cfg.StylePresets.Count}, Glossary={cfg.Glossary.Count}).";
            _fileLogger.Info(
                "Config",
                $"Imported config (Mode={cfg.DefaultMode}, Model={cfg.Model}, Presets={cfg.StylePresets.Count}, Glossary={cfg.Glossary.Count}, PrimaryKeyIncluded={cfg.ApiKey is not null}, FallbackKeyIncluded={cfg.FallbackApiKey is not null}).");
            applied = true;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
        return applied;
    }

    private bool DrawImportPresetsModal()
    {
        const string modalId = "Import Style Presets###ImportPresetsModal";
        if (_openImportPresetsModal)
        {
            ImGui.OpenPopup(modalId);
            _openImportPresetsModal = false;
        }

        var applied = false;
        if (!ImGui.BeginPopupModal(modalId, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return false;
        }

        ImGui.TextUnformatted("Paste exported MADTranslate presets JSON (envelope, array, or single preset):");
        ImGui.Checkbox("Replace all existing presets (unchecked = merge by name)", ref _presetImportReplaceAll);
        if (ImGui.Button("Paste from Clipboard"))
        {
            _presetImportText = ImGui.GetClipboardText() ?? string.Empty;
            _presetImportPreview = ConfigTransferCodec.ImportStylePresets(_presetImportText);
        }

        if (ImGui.InputTextMultiline("##presetImportJson", ref _presetImportText, 131072, new Vector2(560, 180)))
        {
            _presetImportPreview = ConfigTransferCodec.ImportStylePresets(_presetImportText);
        }

        var preview = _presetImportPreview;
        if (preview is null)
        {
            ImGui.TextDisabled("Paste JSON above to validate and preview before importing.");
        }
        else if (!preview.Success || preview.Value is null)
        {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), preview.ErrorMessage ?? "Invalid presets JSON.");
        }
        else
        {
            var names = new string[preview.Value.Count];
            for (var i = 0; i < preview.Value.Count; i++)
            {
                names[i] = preview.Value[i].Name;
            }
            var skippedSuffix = preview.SkippedCount > 0 ? $", {preview.SkippedCount} skipped" : string.Empty;
            ImGui.TextColored(
                new Vector4(0.55f, 0.9f, 0.55f, 1f),
                $"Ready: {preview.Value.Count} preset(s){skippedSuffix} — {string.Join(", ", names)}");
        }

        ImGui.Separator();
        var canImport = preview is { Success: true, Value: not null };
        ImGui.BeginDisabled(!canImport);
        if (ImGui.Button("Import") && preview?.Value is not null)
        {
            var summary = ConfigTransferCodec.MergeStylePresets(_config.StylePresets, preview.Value, _presetImportReplaceAll);
            if (_presetImportReplaceAll &&
                !string.IsNullOrWhiteSpace(_config.ActiveStylePresetName) &&
                _config.FindStylePresetInstructions(_config.ActiveStylePresetName) is null)
            {
                _config.ActiveStylePresetName = string.Empty;
            }

            _presetTransferIsError = false;
            _presetTransferStatus = _presetImportReplaceAll
                ? $"Replaced presets with {summary.Total} imported preset(s)."
                : $"Imported presets: {summary.Added} added, {summary.Updated} updated (total: {summary.Total}).";
            _fileLogger.Info(
                "Config",
                $"Imported style presets (ReplaceAll={_presetImportReplaceAll}, Added={summary.Added}, Updated={summary.Updated}, Total={summary.Total}).");
            applied = true;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
        return applied;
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
                var maskEmoticons = mode != ProcessingMode.Enhance || _config.PreserveEmoticonsInEnhance;
                var macroMask = _macroMasker.Mask(sample, maskEmoticons: maskEmoticons);
                var result = await service.TranslateAsync(new TranslationRequest(
                    Text: macroMask.MaskedText,
                    SourceLanguage: _config.SourceLanguage,
                    TargetLanguage: _config.TargetLanguage,
                    Channel: ChatChannel.Party,
                    Mode: mode,
                    StyleInstructions: styleInstructions,
                    SpeakerGender: _config.SpeakerGender)).ConfigureAwait(false);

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

                    var truncTag = result.Truncated ? " [TRUNCATED by max_tokens]" : string.Empty;
                    _testStatus = $"OK ({result.ProviderId}, {modeLabel}, {label}){truncTag}: {finalOutput}";
                    if (result.Truncated)
                    {
                        _fileLogger.Warn("Test", $"Connection test output hit max_tokens ({_config.MaxTokens}).");
                    }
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
