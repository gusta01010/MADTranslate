using System;
using System.IO;
using System.Net.Http;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using TcheTranslate.Core.Context;
using TcheTranslate.Core.Logging;
using TcheTranslate.Core.Models;
using TcheTranslate.Core.Parsing;
using TcheTranslate.Core.Providers;
using TcheTranslate.Core.Services;
using TcheTranslate.Plugin.Game;
using TcheTranslate.Plugin.Services;
using TcheTranslate.Plugin.UI;

namespace TcheTranslate.Plugin;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/tche";

    private readonly Configuration _config;
    private readonly DailyFileLogger _fileLogger;
    private readonly HttpClient _httpClient = new();
    private readonly ChannelChatContextBuffer _chatContextBuffer = new(maxPerChannel: 20);
    private readonly TranslationHistoryBuffer _historyBuffer = new(capacity: 50);
    private readonly WindowSystem _windowSystem = new("TcheTranslate");
    private readonly DtrBarController _dtrBarController;
    private readonly ChatContextListener _chatContextListener;
    private readonly ConfigWindow _configWindow;
    private readonly OutboundChatHook _outboundChatHook;

    private volatile TranslationService _translationService = null!;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        PluginServices.Initialize(pluginInterface);

        _config = PluginServices.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        var logDir = Path.Combine(PluginServices.PluginInterface.ConfigDirectory.FullName, "logs");
        _fileLogger = new DailyFileLogger(
            logDir,
            isEnabled: () => _config.EnableFileLogging,
            getRetentionDays: () => _config.LogRetentionDays,
            onInternalError: ex => PluginServices.Log.Warning(ex, "TcheTranslate file logger failed to write."));

        RebuildTranslationService();

        _dtrBarController = new DtrBarController(_config, ToggleEnabledFromDtrBar);
        _chatContextListener = new ChatContextListener(_config, _chatContextBuffer);
        _outboundChatHook = new OutboundChatHook(
            _config,
            () => _translationService,
            _chatContextBuffer,
            _historyBuffer,
            _fileLogger,
            onInFlightChanged: count => _dtrBarController.SetInFlightCount(count));

        _configWindow = new ConfigWindow(
            _config,
            SaveConfiguration,
            () => _translationService,
            _chatContextBuffer,
            _historyBuffer,
            _fileLogger);

        _windowSystem.AddWindow(_configWindow);

        PluginServices.CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens TcheTranslate settings. Subcommands: on, off, toggle, lang <target>, mode translate|grammar|enhance, style <name|none>, help."
        });

        PluginServices.PluginInterface.UiBuilder.Draw += DrawUi;
        PluginServices.PluginInterface.UiBuilder.OpenConfigUi += OpenConfigUi;
        PluginServices.PluginInterface.UiBuilder.OpenMainUi += OpenConfigUi;

        PluginServices.Log.Information(
            "TcheTranslate initialized (Outgoing Auto-Translation: {Enabled}, LogDir: {LogDir}).",
            _config.Enabled,
            logDir);

        _fileLogger.Info(
            "Plugin",
            $"Initialized (Enabled={_config.Enabled}, Mode={_config.DefaultMode}, Source={_config.SourceLanguage}, Target={_config.TargetLanguage}, Model={_config.Model}, BaseUrl={_config.ApiBaseUrl}, MaxTokens={_config.MaxTokens}, Reasoning={_config.ReasoningEffort}, FallbackEnabled={_config.EnableFallbackProvider}, Context={_config.ContextMessageCount}, Glossary={_config.Glossary.Count}, LogMessageContents={_config.LogMessageContents}, RetentionDays={_config.LogRetentionDays}).");
    }

    private void ToggleEnabledFromDtrBar()
    {
        _config.Enabled = !_config.Enabled;
        SaveConfiguration();
    }

    private void RebuildTranslationService()
    {
        var glossary = _config.BuildGlossaryDictionary();

        var primaryOptions = new OpenAiCompatibleOptions(
            BaseUrl: _config.ApiBaseUrl,
            ApiKey: _config.ApiKey,
            Model: _config.Model,
            Temperature: _config.Temperature,
            TimeoutSeconds: _config.TimeoutSeconds,
            ProviderId: "primary",
            DisplayName: "Primary LLM",
            MaxTokens: _config.MaxTokens,
            ReasoningEffort: _config.ReasoningEffort);

        var primaryProvider = new OpenAiCompatibleProvider(
            _httpClient,
            primaryOptions,
            glossary: glossary,
            customInstructions: _config.CustomSystemInstructions);

        ILlmTranslationProvider? fallbackProvider = null;
        if (_config.EnableFallbackProvider &&
            !string.IsNullOrWhiteSpace(_config.FallbackApiBaseUrl) &&
            !string.IsNullOrWhiteSpace(_config.FallbackModel))
        {
            var fallbackOptions = new OpenAiCompatibleOptions(
                BaseUrl: _config.FallbackApiBaseUrl,
                ApiKey: _config.FallbackApiKey,
                Model: _config.FallbackModel,
                Temperature: _config.Temperature,
                TimeoutSeconds: _config.TimeoutSeconds,
                ProviderId: "fallback",
                DisplayName: "Fallback LLM",
                MaxTokens: _config.MaxTokens,
                ReasoningEffort: _config.ReasoningEffort);

            fallbackProvider = new OpenAiCompatibleProvider(
                _httpClient,
                fallbackOptions,
                glossary: glossary,
                customInstructions: _config.CustomSystemInstructions);
        }

        _translationService = new TranslationService(primaryProvider, fallbackProvider);
    }

    private void OnCommand(string command, string args)
    {
        var parsed = TcheCommandParser.Parse(args);
        switch (parsed.Kind)
        {
            case TcheSubcommandKind.OpenWindow:
                _configWindow.Toggle();
                break;

            case TcheSubcommandKind.Enable:
                _config.Enabled = true;
                SaveConfiguration();
                PluginServices.ChatGui.Print("[TcheTranslate] Enabled.");
                break;

            case TcheSubcommandKind.Disable:
                _config.Enabled = false;
                SaveConfiguration();
                PluginServices.ChatGui.Print("[TcheTranslate] Disabled.");
                break;

            case TcheSubcommandKind.Toggle:
                _config.Enabled = !_config.Enabled;
                SaveConfiguration();
                PluginServices.ChatGui.Print($"[TcheTranslate] {(_config.Enabled ? "Enabled" : "Disabled")}.");
                break;

            case TcheSubcommandKind.SetLanguage:
                _config.TargetLanguage = parsed.Argument;
                SaveConfiguration();
                PluginServices.ChatGui.Print($"[TcheTranslate] Target language set to: {parsed.Argument}");
                break;

            case TcheSubcommandKind.SetMode:
                _config.DefaultMode = parsed.Argument switch
                {
                    "grammar" => ProcessingMode.GrammarFix,
                    "enhance" => ProcessingMode.Enhance,
                    _ => ProcessingMode.Translate
                };
                SaveConfiguration();
                PluginServices.ChatGui.Print($"[TcheTranslate] Mode set to: {_config.DefaultMode}");
                break;

            case TcheSubcommandKind.SetStyle:
                if (parsed.Argument.Equals("none", StringComparison.OrdinalIgnoreCase) ||
                    parsed.Argument.Equals("clear", StringComparison.OrdinalIgnoreCase) ||
                    parsed.Argument.Equals("off", StringComparison.OrdinalIgnoreCase))
                {
                    _config.ActiveStylePresetName = string.Empty;
                    SaveConfiguration();
                    PluginServices.ChatGui.Print("[TcheTranslate] Style preset cleared.");
                    break;
                }

                var matched = _config.StylePresets.Find(p =>
                    p.Name.Trim().Equals(parsed.Argument, StringComparison.OrdinalIgnoreCase));
                if (matched is null)
                {
                    PluginServices.ChatGui.PrintError($"[TcheTranslate] Style preset '{parsed.Argument}' not found.");
                    break;
                }

                _config.ActiveStylePresetName = matched.Name;
                SaveConfiguration();
                PluginServices.ChatGui.Print($"[TcheTranslate] Active style preset set to: {matched.Name}");
                break;

            case TcheSubcommandKind.Help:
                PluginServices.ChatGui.Print("[TcheTranslate] Commands: /tche | on | off | toggle | lang <target> | mode translate|grammar|enhance | style <name|none>");
                break;

            case TcheSubcommandKind.Invalid:
                PluginServices.ChatGui.PrintError($"[TcheTranslate] {parsed.Error}");
                break;
        }
    }

    private void DrawUi()
    {
        _windowSystem.Draw();
    }

    private void OpenConfigUi()
    {
        _configWindow.IsOpen = true;
    }

    private void SaveConfiguration()
    {
        PluginServices.PluginInterface.SavePluginConfig(_config);
        RebuildTranslationService();
        _dtrBarController.Refresh();

        _fileLogger.Info(
            "Config",
            $"Saved (Enabled={_config.Enabled}, Mode={_config.DefaultMode}, Source={_config.SourceLanguage}, Target={_config.TargetLanguage}, Style={(_config.ActiveStylePresetName.Length == 0 ? "none" : _config.ActiveStylePresetName)}, Model={_config.Model}, BaseUrl={_config.ApiBaseUrl}, MaxTokens={_config.MaxTokens}, Reasoning={_config.ReasoningEffort}, FallbackEnabled={_config.EnableFallbackProvider}, SkipTrivial={_config.SkipTrivialMessages}, AutoSplit={_config.AutoSplitLongMessages}, Context={_config.ContextMessageCount}, Styles={_config.StylePresets.Count}, Glossary={_config.Glossary.Count}, FileLogging={_config.EnableFileLogging}, LogMessageContents={_config.LogMessageContents}, RetentionDays={_config.LogRetentionDays}).");
    }

    public void Dispose()
    {
        _fileLogger.Info("Plugin", "Disposing TcheTranslate.");

        PluginServices.PluginInterface.UiBuilder.Draw -= DrawUi;
        PluginServices.PluginInterface.UiBuilder.OpenConfigUi -= OpenConfigUi;
        PluginServices.PluginInterface.UiBuilder.OpenMainUi -= OpenConfigUi;

        PluginServices.CommandManager.RemoveHandler(CommandName);
        _windowSystem.RemoveAllWindows();

        _outboundChatHook.Dispose();
        _chatContextListener.Dispose();
        _dtrBarController.Dispose();
        _httpClient.Dispose();
        _fileLogger.Dispose();
    }
}
