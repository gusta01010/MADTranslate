using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using MADTranslate.Core.Models;
using MADTranslate.Plugin.Game;

namespace MADTranslate.Plugin.UI;

/// <summary>
/// Compact non-blocking floating window shown when <c>PreviewBeforeSend</c> is enabled,
/// allowing the player to review, edit, cancel, or regenerate an outbound draft with an optional steering hint.
/// </summary>
public sealed class PreviewWindow : Window
{
    private readonly Configuration _config;
    private readonly Action<OutboundChatHook.PendingOutboundDraft, string> _onSend;
    private readonly Action<OutboundChatHook.PendingOutboundDraft> _onCancel;
    private readonly Action<OutboundChatHook.PendingOutboundDraft, string?, Action<OutboundChatHook.PendingOutboundDraft, bool>> _onRegenerate;

    private readonly Queue<OutboundChatHook.PendingOutboundDraft> _queue = new();
    private OutboundChatHook.PendingOutboundDraft? _current;
    private string _editBuffer = string.Empty;
    private string _hintBuffer = string.Empty;
    private bool _suppressCancelOnClose;

    public PreviewWindow(
        Configuration config,
        Action<OutboundChatHook.PendingOutboundDraft, string> onSend,
        Action<OutboundChatHook.PendingOutboundDraft> onCancel,
        Action<OutboundChatHook.PendingOutboundDraft, string?, Action<OutboundChatHook.PendingOutboundDraft, bool>> onRegenerate)
        : base("MADTranslate Preview###MADTranslatePreview", ImGuiWindowFlags.NoCollapse)
    {
        _config = config;
        _onSend = onSend;
        _onCancel = onCancel;
        _onRegenerate = onRegenerate;

        Size = new Vector2(540, 235);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(420, 195),
            MaximumSize = new Vector2(960, 480)
        };
    }

    /// <summary>
    /// Must be called on the FFXIV Framework thread.
    /// </summary>
    public void Enqueue(OutboundChatHook.PendingOutboundDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (_current is null)
        {
            SetCurrent(draft);
        }
        else
        {
            _queue.Enqueue(draft);
        }

        IsOpen = true;
    }

    public void ClearAll()
    {
        _queue.Clear();
        _current = null;
        _editBuffer = string.Empty;
        _hintBuffer = string.Empty;
        _suppressCancelOnClose = true;
        IsOpen = false;
        _suppressCancelOnClose = false;
    }

    public override void Draw()
    {
        var draft = _current;
        if (draft is null)
        {
            _suppressCancelOnClose = true;
            IsOpen = false;
            _suppressCancelOnClose = false;
            return;
        }

        var modeLabel = draft.Mode switch
        {
            ProcessingMode.GrammarFix => "GRAM",
            ProcessingMode.Enhance => "ENH",
            _ => $"->{draft.TargetLanguage}"
        };
        var queueSuffix = _queue.Count > 0 ? $"  |  +{_queue.Count} queued" : string.Empty;
        var styleSuffix = string.IsNullOrWhiteSpace(draft.StyleName) ? string.Empty : $"  |  {draft.StyleName}";

        ImGui.TextUnformatted($"[{draft.Channel}] {modeLabel}{styleSuffix}  ({draft.ProviderId}, {draft.LatencyMs}ms){queueSuffix}");
        if (draft.Truncated)
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(1f, 0.72f, 0.25f, 1f), "[TRUNCATED]");
        }

        ImGui.TextDisabled($"Original: {draft.ReadableOriginal}");
        ImGui.Separator();

        ImGui.InputTextMultiline("##previewDraft", ref _editBuffer, 1024, new Vector2(-1, 68));

        var totalBytes = Encoding.UTF8.GetByteCount(draft.CommandPrefix + _editBuffer);
        var byteColor = totalBytes > 500 && !_config.AutoSplitLongMessages
            ? new Vector4(1f, 0.45f, 0.45f, 1f)
            : new Vector4(0.65f, 0.65f, 0.65f, 1f);
        ImGui.TextColored(byteColor, $"{totalBytes}/500 bytes");
        if (draft.HasBinaryPayloads)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("Keep ⟦n⟧ placeholders to preserve Auto-Translate/links.");
        }

        if (!string.IsNullOrEmpty(draft.LastError))
        {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), $"Regen error: {draft.LastError}");
        }

        // Row 1: Regenerate + small one-line steering hint box
        ImGui.BeginDisabled(draft.IsRegenerating);
        if (ImGui.Button(draft.IsRegenerating ? "Regenerating..." : "Regenerate"))
        {
            TriggerRegenerate(draft);
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint(
                "##regenHint",
                "Optional tweak (e.g. shorter, more polite, casual)...",
                ref _hintBuffer,
                256,
                ImGuiInputTextFlags.EnterReturnsTrue))
        {
            TriggerRegenerate(draft);
        }
        ImGui.EndDisabled();

        // Row 2: Send / Cancel
        var canSend = !draft.IsRegenerating && !string.IsNullOrWhiteSpace(_editBuffer);
        ImGui.BeginDisabled(!canSend);
        if (ImGui.Button("Send", new Vector2(100, 0)))
        {
            var textToSend = _editBuffer;
            _onSend(draft, textToSend);
            AdvanceOrClose();
        }
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Cancel", new Vector2(90, 0)))
        {
            _onCancel(draft);
            AdvanceOrClose();
        }
    }

    public override void OnClose()
    {
        if (_suppressCancelOnClose || _current is null)
        {
            return;
        }

        var closing = _current;
        _onCancel(closing);
        AdvanceOrClose();
    }

    private void TriggerRegenerate(OutboundChatHook.PendingOutboundDraft draft)
    {
        _onRegenerate(draft, _hintBuffer, (updated, success) =>
        {
            if (success && ReferenceEquals(_current, updated))
            {
                _editBuffer = updated.DraftText;
            }
        });
    }

    private void SetCurrent(OutboundChatHook.PendingOutboundDraft draft)
    {
        _current = draft;
        _editBuffer = draft.DraftText;
        _hintBuffer = string.Empty;
    }

    private void AdvanceOrClose()
    {
        if (_queue.Count > 0)
        {
            SetCurrent(_queue.Dequeue());
            IsOpen = true;
        }
        else
        {
            _current = null;
            _editBuffer = string.Empty;
            _hintBuffer = string.Empty;
            _suppressCancelOnClose = true;
            IsOpen = false;
            _suppressCancelOnClose = false;
        }
    }
}
