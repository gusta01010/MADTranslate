using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.Shell;
using TcheTranslate.Core.Context;
using TcheTranslate.Core.Logging;
using TcheTranslate.Core.Models;
using TcheTranslate.Core.Parsing;
using TcheTranslate.Core.Services;
using TcheTranslate.Core.Tokens;
using TcheTranslate.Plugin.Services;

namespace TcheTranslate.Plugin.Game;

/// <summary>
/// Intercepts outgoing FFXIV chat submissions (via ShellCommandModule.ExecuteCommandInner and
/// UIModule.ProcessChatBoxEntry), masks SeString links and FFXIV text macros, translates
/// asynchronously via the configured LLM, and re-injects the sanitized message on the main thread.
/// </summary>
public sealed class OutboundChatHook : IDisposable
{
    /// <summary>
    /// Standard chat sanitization flags preserving ASCII, Unicode, SeString Payloads (0x40), and CJK (0x400).
    /// </summary>
    private const AllowedEntities SafeChatEntities =
        AllowedEntities.UppercaseLetters
        | AllowedEntities.LowercaseLetters
        | AllowedEntities.Numbers
        | AllowedEntities.SpecialCharacters
        | AllowedEntities.CharacterList
        | AllowedEntities.OtherCharacters
        | AllowedEntities.Payloads
        | AllowedEntities.Unknown9
        | AllowedEntities.CJK;

    private unsafe delegate void ProcessChatBoxEntryDelegate(
        UIModule* thisPtr,
        Utf8String* message,
        nint a4,
        bool saveToHistory);

    private unsafe delegate void ExecuteCommandInnerDelegate(
        ShellCommandModule* thisPtr,
        Utf8String* command,
        UIModule* uiModule);

    private enum InterceptOrigin
    {
        ExecuteCommandInner,
        ProcessChatBoxEntry
    }

    private readonly Configuration _config;
    private readonly Func<TranslationService> _getTranslationService;
    private readonly ChannelChatContextBuffer _chatContextBuffer;
    private readonly TranslationHistoryBuffer _historyBuffer;
    private readonly DailyFileLogger? _fileLogger;
    private readonly Action<int>? _onInFlightChanged;

    private readonly OutboundCommandParser _parser = new();
    private readonly TextMacroMasker _macroMasker = new();
    private readonly SeStringMasker _seStringMasker = new();
    private readonly Hook<ProcessChatBoxEntryDelegate> _processChatBoxHook;
    private readonly Hook<ExecuteCommandInnerDelegate> _executeCommandHook;
    private readonly CancellationTokenSource _disposeCts = new();

    private int _inFlightCount;
    private bool _isSendingTranslated;
    private bool _disposed;

    public unsafe OutboundChatHook(
        Configuration config,
        Func<TranslationService> getTranslationService,
        ChannelChatContextBuffer chatContextBuffer,
        TranslationHistoryBuffer historyBuffer,
        DailyFileLogger? fileLogger = null,
        Action<int>? onInFlightChanged = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _getTranslationService = getTranslationService ?? throw new ArgumentNullException(nameof(getTranslationService));
        _chatContextBuffer = chatContextBuffer ?? throw new ArgumentNullException(nameof(chatContextBuffer));
        _historyBuffer = historyBuffer ?? throw new ArgumentNullException(nameof(historyBuffer));
        _fileLogger = fileLogger;
        _onInFlightChanged = onInFlightChanged;

        var processChatBoxAddr = (nint)UIModule.MemberFunctionPointers.ProcessChatBoxEntry;
        _processChatBoxHook = PluginServices.GameInteropProvider.HookFromAddress<ProcessChatBoxEntryDelegate>(
            processChatBoxAddr,
            ProcessChatBoxEntryDetour);
        _processChatBoxHook.Enable();

        var executeCmdAddr = (nint)ShellCommandModule.MemberFunctionPointers.ExecuteCommandInner;
        _executeCommandHook = PluginServices.GameInteropProvider.HookFromAddress<ExecuteCommandInnerDelegate>(
            executeCmdAddr,
            ExecuteCommandInnerDetour);
        _executeCommandHook.Enable();

        PluginServices.Log.Information(
            "OutboundChatHook enabled (ProcessChatBoxEntry=0x{ProcessAddr:X}, ExecuteCommandInner=0x{ExecAddr:X}).",
            processChatBoxAddr,
            executeCmdAddr);

        _fileLogger?.Info(
            "Hook",
            $"OutboundChatHook enabled (ProcessChatBoxEntry=0x{processChatBoxAddr:X}, ExecuteCommandInner=0x{executeCmdAddr:X}).");
    }

    private unsafe void ProcessChatBoxEntryDetour(
        UIModule* thisPtr,
        Utf8String* message,
        nint a4,
        bool saveToHistory)
    {
        if (_disposed || _isSendingTranslated || !_config.Enabled || message == null)
        {
            _processChatBoxHook.Original(thisPtr, message, a4, saveToHistory);
            return;
        }

        if (!TryHandleInterceptedMessage(
                message,
                InterceptOrigin.ProcessChatBoxEntry,
                a4,
                saveToHistory))
        {
            _processChatBoxHook.Original(thisPtr, message, a4, saveToHistory);
        }
    }

    private unsafe void ExecuteCommandInnerDetour(
        ShellCommandModule* thisPtr,
        Utf8String* command,
        UIModule* uiModule)
    {
        if (_disposed || _isSendingTranslated || !_config.Enabled || command == null)
        {
            _executeCommandHook.Original(thisPtr, command, uiModule);
            return;
        }

        // Skip lines executed by in-game macros (MacroCurrentLine is -1 when idle, >= 0 during macro execution)
        var rsm = RaptureShellModule.Instance();
        if (rsm != null && rsm->MacroCurrentLine >= 0)
        {
            _executeCommandHook.Original(thisPtr, command, uiModule);
            return;
        }

        if (!TryHandleInterceptedMessage(
                command,
                InterceptOrigin.ExecuteCommandInner,
                nint.Zero,
                saveToHistory: false))
        {
            _executeCommandHook.Original(thisPtr, command, uiModule);
        }
    }

    /// <summary>
    /// Returns true if the message was intercepted (handled or suppressed for async translation),
    /// or false if the caller should forward to Original immediately.
    /// </summary>
    private unsafe bool TryHandleInterceptedMessage(
        Utf8String* rawUtf8,
        InterceptOrigin origin,
        nint a4,
        bool saveToHistory)
    {
        byte[] rawBytes;
        SeStringMaskResult seMask;
        try
        {
            rawBytes = rawUtf8->AsSpan().ToArray();
            seMask = _seStringMasker.Mask(rawBytes);
        }
        catch (Exception ex)
        {
            PluginServices.Log.Error(ex, "Failed to read incoming Utf8String in {Origin}.", origin);
            _fileLogger?.Error("Hook", $"Failed to read incoming Utf8String in {origin}.", ex);
            return false;
        }

        var parsed = _parser.Parse(seMask.PlainTextWithPlaceholders, _config.BypassPrefix);
        var rsm = RaptureShellModule.Instance();
        var activeChatType = rsm != null ? rsm->ChatType : -1;
        var effectiveChannel = parsed.Channel == ChatChannel.ActiveDefault
            ? ActiveChannelResolver.FromChatType(activeChatType)
            : parsed.Channel;

        var payloadInfo = seMask.HasBinaryPayloads
            ? $"{seMask.PayloadGroups.Count} ({_seStringMasker.DescribePayloadTypes(seMask)})"
            : "0";

        _fileLogger?.Debug(
            "Hook",
            $"{origin} (activeChatType={activeChatType}, resolvedChannel={effectiveChannel}, action={parsed.Action}, bytes={rawBytes.Length}, sePayloads={payloadInfo}).");

        switch (parsed.Action)
        {
            case OutboundAction.PassThrough:
                return false;

            case OutboundAction.BypassAndStrip:
                var bypassedBytes = _seStringMasker.RestoreToEncodedBytes(parsed.CommandPrefix, parsed.Body, seMask);
                if (bypassedBytes.Length == 0)
                {
                    return true;
                }

                _fileLogger?.Debug(
                    "Outbound",
                    _config.LogMessageContents
                        ? $"Bypassed via {origin} ({effectiveChannel}, {bypassedBytes.Length}B): {parsed.CommandPrefix}{parsed.Body}"
                        : $"Bypassed via {origin} ({effectiveChannel}, {bypassedBytes.Length}B).");

                SendEncodedToGame(bypassedBytes, origin, a4, saveToHistory);
                return true;

            case OutboundAction.Translate:
                if (!_config.IsChannelEnabled(effectiveChannel))
                {
                    _fileLogger?.Debug("Outbound", $"Channel {effectiveChannel} is disabled; passing through.");
                    return false;
                }

                // Mask text macros (<t>, <pos>, <se.1>, <item>, etc.) using indices after any SeString payloads
                var macroMask = _macroMasker.Mask(parsed.Body, startIndex: seMask.PayloadGroups.Count);
                if (!macroMask.HasTranslatableText)
                {
                    _fileLogger?.Debug("Outbound", $"Message on {effectiveChannel} contains only macros/links; passing through.");
                    return false;
                }

                // Instant 0 ms pass-through for trivial chat (shorthand, laughter, emoticons, numbers, punctuation)
                // Bypassed in Enhance mode so even short greetings like "hi" get rewritten in the active persona.
                var effectiveMode = _config.ResolveMode(effectiveChannel);
                if (_config.SkipTrivialMessages &&
                    effectiveMode != ProcessingMode.Enhance &&
                    TrivialChatFilter.IsTrivial(macroMask.MaskedText))
                {
                    _fileLogger?.Debug("Outbound", $"Message on {effectiveChannel} is trivial; passing through.");
                    return false;
                }

                // Capture transient AgentChatLog link state (<item>, <quest>, <status>, <pf>) before FFXIV clears it
                var linkSnapshot = ChatLinkSnapshot.CaptureIfNeeded(macroMask.Tokens);
                if (linkSnapshot is not null)
                {
                    _fileLogger?.Debug("Hook", $"Captured chat link snapshot: {linkSnapshot.Describe()}.");
                }

                // Suppress raw send and translate asynchronously off the main thread
                _ = Task.Run(() => TranslateAndSendAsync(
                    rawBytes,
                    parsed,
                    effectiveChannel,
                    seMask,
                    macroMask,
                    linkSnapshot,
                    origin,
                    a4,
                    saveToHistory,
                    _disposeCts.Token));
                return true;

            default:
                return false;
        }
    }

    private async Task TranslateAndSendAsync(
        byte[] rawOriginalBytes,
        ParsedOutboundMessage parsed,
        ChatChannel effectiveChannel,
        SeStringMaskResult seMask,
        TextMacroMaskResult macroMask,
        ChatLinkSnapshot? linkSnapshot,
        InterceptOrigin origin,
        nint a4,
        bool saveToHistory,
        CancellationToken cancellationToken)
    {
        NotifyInFlight(+1);
        try
        {
            var service = _getTranslationService();
            var mode = _config.ResolveMode(effectiveChannel);
            var targetLanguage = _config.ResolveTargetLanguage(effectiveChannel);
            var styleName = mode == ProcessingMode.GrammarFix
                ? string.Empty
                : _config.ResolveStylePresetName(effectiveChannel);
            var styleInstructions = mode == ProcessingMode.GrammarFix
                ? null
                : _config.FindStylePresetInstructions(styleName);

            // Use real read-only same-channel chat history for Translate and Enhance (0-20 messages).
            // GrammarFix omits chat history so it stays strictly faithful to the player's own sentence.
            var contextChannel = effectiveChannel == ChatChannel.Reply ? ChatChannel.Tell : effectiveChannel;
            var recentContext = mode != ProcessingMode.GrammarFix && _config.ContextMessageCount > 0
                ? _chatContextBuffer.GetRecent(contextChannel, _config.ContextMessageCount)
                : null;

            var request = new TranslationRequest(
                Text: macroMask.MaskedText,
                SourceLanguage: _config.SourceLanguage,
                TargetLanguage: targetLanguage,
                Channel: effectiveChannel,
                RecentContext: recentContext,
                Mode: mode,
                StyleInstructions: styleInstructions);

            var result = await service.TranslateAsync(request, cancellationToken).ConfigureAwait(false);
            if (_disposed || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!_config.Enabled)
            {
                _fileLogger?.Info(
                    "Outbound",
                    $"Discarded late result ({effectiveChannel}, {mode}, {result.LatencyMs}ms) because plugin was disabled while in-flight.");
                return;
            }

            if (result.Success && !string.IsNullOrWhiteSpace(result.TranslatedText))
            {
                var restoredMacros = _macroMasker.Restore(result.TranslatedText, macroMask.Tokens);
                var displayTranslated = _config.NormalizeForFfxivFont
                    ? Utf8ChatSanitizer.NormalizeForFfxivFont(restoredMacros)
                    : restoredMacros;

                IReadOnlyList<byte[]> encodedChunks;
                if (_config.AutoSplitLongMessages && !seMask.HasBinaryPayloads)
                {
                    var textChunks = Utf8ChatSanitizer.SplitForChat(
                        parsed.CommandPrefix,
                        displayTranslated,
                        normalizeForFfxivFont: false);
                    if (textChunks.Count == 0)
                    {
                        return;
                    }

                    var list = new List<byte[]>(textChunks.Count);
                    foreach (var chunk in textChunks)
                    {
                        list.Add(Encoding.UTF8.GetBytes(chunk));
                    }
                    encodedChunks = list;
                }
                else
                {
                    var encodedBytes = _seStringMasker.RestoreToEncodedBytes(
                        parsed.CommandPrefix,
                        displayTranslated,
                        seMask,
                        normalizeForFfxivFont: false);
                    if (encodedBytes.Length == 0)
                    {
                        return;
                    }

                    encodedChunks = [encodedBytes];
                }

                var totalOutputBytes = 0;
                foreach (var c in encodedChunks)
                {
                    totalOutputBytes += c.Length;
                }

                var inputBytes = Encoding.UTF8.GetByteCount(parsed.Body);
                var sourceLabel = $"{result.LatencyMs}ms";
                var modeLabel = mode switch
                {
                    ProcessingMode.GrammarFix => "GRAM",
                    ProcessingMode.Enhance => "ENH",
                    _ => $"->{targetLanguage}"
                };
                var styleTag = string.IsNullOrWhiteSpace(styleName) ? string.Empty : $", style={styleName}";
                var ctxTag = recentContext is { Count: > 0 } ? $", ctx={recentContext.Count}" : string.Empty;
                var chunksTag = encodedChunks.Count > 1 ? $", chunks={encodedChunks.Count}" : string.Empty;
                var readableOriginal = _seStringMasker.FormatReadableText(parsed.Body, seMask);
                var readableTranslated = _seStringMasker.FormatReadableText(displayTranslated, seMask);

                _historyBuffer.Add(new TranslationHistoryEntry(
                    Timestamp: DateTimeOffset.Now,
                    Channel: effectiveChannel,
                    TargetLanguage: targetLanguage,
                    OriginalText: readableOriginal,
                    TranslatedText: readableTranslated,
                    ProviderId: result.ProviderId,
                    LatencyMs: result.LatencyMs,
                    Success: true,
                    Mode: mode));

                if (result.Truncated)
                {
                    _fileLogger?.Warn(
                        "Outbound",
                        $"Output hit max_tokens ({_config.MaxTokens}) on {effectiveChannel} ({result.ProviderId}); reply may be truncated.");
                }

                _fileLogger?.Info(
                    "Outbound",
                    _config.LogMessageContents
                        ? $"Processed via {origin} ({effectiveChannel}, {modeLabel}{styleTag}{ctxTag}, {result.ProviderId}, {sourceLabel}, {inputBytes}B->{totalOutputBytes}B{chunksTag}, macros={macroMask.Tokens.Count}, payloads={seMask.PayloadGroups.Count}): \"{readableOriginal}\" -> \"{readableTranslated}\""
                        : $"Processed via {origin} ({effectiveChannel}, {modeLabel}{styleTag}{ctxTag}, {result.ProviderId}, {sourceLabel}, {inputBytes}B->{totalOutputBytes}B{chunksTag}, macros={macroMask.Tokens.Count}, payloads={seMask.PayloadGroups.Count}).");

                await PluginServices.Framework.RunOnFrameworkThread(() =>
                {
                    if (_disposed || !_config.Enabled)
                    {
                        return;
                    }

                    for (var i = 0; i < encodedChunks.Count; i++)
                    {
                        if (i == 0)
                        {
                            linkSnapshot?.Restore();
                        }

                        SendEncodedToGame(encodedChunks[i], origin, a4, saveToHistory);
                    }

                    if (_config.ShowLocalPreview)
                    {
                        var prefixTag = mode switch
                        {
                            ProcessingMode.GrammarFix => "TcheTranslate | GRAM",
                            ProcessingMode.Enhance => "TcheTranslate | ENH",
                            _ => "TcheTranslate"
                        };
                        PluginServices.ChatGui.Print($"[{prefixTag} | {sourceLabel}] {readableOriginal} -> {readableTranslated}");
                    }
                }).ConfigureAwait(false);

                return;
            }

            var error = result.ErrorMessage ?? "Unknown error";
            _historyBuffer.Add(new TranslationHistoryEntry(
                Timestamp: DateTimeOffset.Now,
                Channel: effectiveChannel,
                TargetLanguage: targetLanguage,
                OriginalText: parsed.Body,
                TranslatedText: string.Empty,
                ProviderId: result.ProviderId,
                LatencyMs: result.LatencyMs,
                Success: false,
                ErrorMessage: error,
                Mode: mode));

            PluginServices.Log.Warning("TcheTranslate failed ({Provider}): {Error}", result.ProviderId, error);
            _fileLogger?.Warn(
                "Outbound",
                $"Translation failed ({effectiveChannel}, {result.ProviderId}, {result.LatencyMs}ms, FallbackSendOriginal={_config.FallbackSendOriginalOnError}): {error}");

            await PluginServices.Framework.RunOnFrameworkThread(() =>
            {
                PluginServices.ChatGui.PrintError($"[TcheTranslate] Translation failed: {error}");

                if (_config.FallbackSendOriginalOnError && !_disposed)
                {
                    linkSnapshot?.Restore();
                    SendEncodedToGame(rawOriginalBytes, origin, a4, saveToHistory);
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Plugin is unloading; ignore cleanly
        }
        catch (Exception ex)
        {
            PluginServices.Log.Error(ex, "Unhandled exception during outbound translation.");
            _fileLogger?.Error("Outbound", "Unhandled exception during outbound translation.", ex);
        }
        finally
        {
            NotifyInFlight(-1);
        }
    }

    private void NotifyInFlight(int delta)
    {
        var count = Math.Max(0, Interlocked.Add(ref _inFlightCount, delta));
        if (_onInFlightChanged is null || _disposed)
        {
            return;
        }

        _ = PluginServices.Framework.RunOnFrameworkThread(() =>
        {
            if (!_disposed)
            {
                _onInFlightChanged(count);
            }
        });
    }

    /// <summary>
    /// Must only be called on the FFXIV main / Framework thread.
    /// </summary>
    private unsafe void SendEncodedToGame(ReadOnlySpan<byte> encodedBytes, InterceptOrigin origin, nint a4, bool saveToHistory)
    {
        if (_disposed || encodedBytes.IsEmpty)
        {
            return;
        }

        var uiModule = UIModule.Instance();
        if (uiModule == null)
        {
            return;
        }

        Utf8String* utf8 = null;
        try
        {
            utf8 = Utf8String.FromSequence(encodedBytes);
            if (utf8 == null)
            {
                return;
            }

            utf8->SanitizeString(SafeChatEntities, null);

            _isSendingTranslated = true;
            try
            {
                if (origin == InterceptOrigin.ExecuteCommandInner)
                {
                    var rsm = RaptureShellModule.Instance();
                    if (rsm == null)
                    {
                        return;
                    }

                    _executeCommandHook.Original(&rsm->ShellCommandModule, utf8, uiModule);
                }
                else
                {
                    _processChatBoxHook.Original(uiModule, utf8, a4, saveToHistory);
                }
            }
            finally
            {
                _isSendingTranslated = false;
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Error(ex, "Failed to re-inject translated chat message via {Origin}.", origin);
            _fileLogger?.Error("Hook", $"Failed to re-inject translated chat message via {origin}.", ex);
        }
        finally
        {
            if (utf8 != null)
            {
                utf8->Dtor(true);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _disposeCts.Cancel();
        _executeCommandHook.Dispose();
        _processChatBoxHook.Dispose();
        _disposeCts.Dispose();
        _fileLogger?.Info("Hook", "OutboundChatHook disposed.");
    }
}
