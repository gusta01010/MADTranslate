using System;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using TcheTranslate.Core.Models;
using TcheTranslate.Plugin.Services;

namespace TcheTranslate.Plugin.UI;

/// <summary>
/// Manages the Server Info Bar (DtrBar) quick-status & toggle badge so the player
/// always knows whether outgoing auto-translation or grammar mode is active.
/// </summary>
public sealed class DtrBarController : IDisposable
{
    private const string EntryTitle = "TcheTranslate";

    private readonly Configuration _config;
    private readonly Action _onToggle;
    private readonly IDtrBarEntry _entry;

    private int _inFlightCount;
    private bool _disposed;

    public DtrBarController(Configuration config, Action onToggle)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _onToggle = onToggle ?? throw new ArgumentNullException(nameof(onToggle));

        _entry = PluginServices.DtrBar.Get(EntryTitle);
        _entry.OnClick = _ => _onToggle();
        Refresh();
    }

    public void SetInFlightCount(int count)
    {
        _inFlightCount = Math.Max(0, count);
        Refresh();
    }

    public void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        _entry.Shown = _config.ShowDtrBar;

        string label;
        if (!_config.Enabled)
        {
            label = "TcheTL: OFF";
        }
        else if (_inFlightCount > 0)
        {
            label = _inFlightCount == 1 ? "TcheTL: ..." : $"TcheTL: ... ({_inFlightCount})";
        }
        else if (_config.DefaultMode == ProcessingMode.GrammarFix)
        {
            label = "TcheTL: GRAM";
        }
        else if (_config.DefaultMode == ProcessingMode.Enhance)
        {
            label = "TcheTL: ENH";
        }
        else
        {
            var targetShort = AbbreviateLanguage(_config.TargetLanguage);
            label = $"TcheTL: {targetShort}";
        }

        _entry.Text = new SeString(new TextPayload(label));

        var modeLine = _config.DefaultMode switch
        {
            ProcessingMode.GrammarFix => "Grammar Fix (same language, no style rewrite)",
            ProcessingMode.Enhance => "Enhance (same language + style preset)",
            _ => $"Translate ({_config.SourceLanguage} -> {_config.TargetLanguage})"
        };
        var statusLine = _config.Enabled ? $"Active — {modeLine}" : "Disabled";
        var styleLine = _config.DefaultMode == ProcessingMode.GrammarFix || string.IsNullOrWhiteSpace(_config.ActiveStylePresetName)
            ? string.Empty
            : $"\nStyle: {_config.ActiveStylePresetName}";
        var tooltipText = $"TcheTranslate: {statusLine}{styleLine}\nModel: {_config.Model}\nClick to toggle ON/OFF | Use /tche help for commands";
        _entry.Tooltip = new SeString(new TextPayload(tooltipText));
    }

    public static string AbbreviateLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return "ON";
        }

        var trimmed = language.Trim();
        return trimmed.ToLowerInvariant() switch
        {
            "english" or "en" or "en-us" or "en-gb" => "EN",
            "portuguese" or "portuguese (br)" or "pt" or "pt-br" => "PT",
            "japanese" or "ja" or "jp" => "JA",
            "korean" or "ko" or "kr" => "KO",
            "spanish" or "es" => "ES",
            "french" or "fr" => "FR",
            "german" or "de" => "DE",
            "chinese" or "zh" or "zh-cn" or "zh-tw" => "ZH",
            _ => trimmed.Length <= 6 ? trimmed.ToUpperInvariant() : trimmed[..6].ToUpperInvariant()
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _entry.Remove();
    }
}
