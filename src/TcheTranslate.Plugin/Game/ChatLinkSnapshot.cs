using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using TcheTranslate.Core.Tokens;

namespace TcheTranslate.Plugin.Game;

/// <summary>
/// Captures and restores transient FFXIV AgentChatLog link state (&lt;item&gt;, &lt;quest&gt;, &lt;status&gt;, &lt;pf&gt;)
/// across asynchronous LLM translation so linked items/quests/PF entries remain clickable when re-injected.
/// Must only be called on the FFXIV main / Framework thread.
/// </summary>
public sealed class ChatLinkSnapshot
{
    public bool HasItem { get; private set; }
    private AgentChatLog.LinkedInventoryItem _linkedItem;
    private byte[] _linkedItemNameBytes = Array.Empty<byte>();
    private uint _contextItemId;
    public uint CapturedItemId => _linkedItem.ItemId != 0 ? _linkedItem.ItemId : _contextItemId;

    public bool HasQuest { get; private set; }
    private uint _linkedQuestId;
    private byte[] _linkedQuestNameBytes = Array.Empty<byte>();

    public bool HasStatus { get; private set; }
    private uint _contextStatusId;
    private byte[] _contextStatusNameBytes = Array.Empty<byte>();

    public bool HasPartyFinder { get; private set; }
    private ulong _linkedPartyFinderId;
    private byte[] _linkedPartyFinderLeaderBytes = Array.Empty<byte>();

    public bool HasAnyLink => HasItem || HasQuest || HasStatus || HasPartyFinder;

    public static unsafe ChatLinkSnapshot? CaptureIfNeeded(IReadOnlyList<MaskedToken> macroTokens)
    {
        if (macroTokens.Count == 0)
        {
            return null;
        }

        bool wantsItem = false, wantsQuest = false, wantsStatus = false, wantsPf = false;
        foreach (var token in macroTokens)
        {
            if (token.OriginalValue.Equals("<item>", StringComparison.OrdinalIgnoreCase))
                wantsItem = true;
            else if (token.OriginalValue.Equals("<quest>", StringComparison.OrdinalIgnoreCase))
                wantsQuest = true;
            else if (token.OriginalValue.Equals("<status>", StringComparison.OrdinalIgnoreCase))
                wantsStatus = true;
            else if (token.OriginalValue.Equals("<pf>", StringComparison.OrdinalIgnoreCase))
                wantsPf = true;
        }

        if (!wantsItem && !wantsQuest && !wantsStatus && !wantsPf)
        {
            return null;
        }

        var agent = AgentChatLog.Instance();
        if (agent == null)
        {
            return null;
        }

        var snapshot = new ChatLinkSnapshot();

        if (wantsItem)
        {
            snapshot.HasItem = true;
            snapshot._linkedItem = agent->LinkedItem;
            snapshot._linkedItemNameBytes = agent->LinkedItemName.AsSpan().ToArray();
            snapshot._contextItemId = agent->ContextItemId;
        }

        if (wantsQuest)
        {
            snapshot.HasQuest = true;
            snapshot._linkedQuestId = agent->LinkedQuestId;
            snapshot._linkedQuestNameBytes = agent->LinkedQuestName.AsSpan().ToArray();
        }

        if (wantsStatus)
        {
            snapshot.HasStatus = true;
            snapshot._contextStatusId = agent->ContextStatusId;
            snapshot._contextStatusNameBytes = agent->ContextStatusName.AsSpan().ToArray();
        }

        if (wantsPf)
        {
            snapshot.HasPartyFinder = true;
            snapshot._linkedPartyFinderId = agent->LinkedPartyFinderId;
            snapshot._linkedPartyFinderLeaderBytes = agent->LinkedPartyFinderLeaderName.AsSpan().ToArray();
        }

        return snapshot;
    }

    public unsafe void Restore()
    {
        var agent = AgentChatLog.Instance();
        if (agent == null)
        {
            return;
        }

        if (HasItem)
        {
            var existingVtbl = agent->LinkedItem.VirtualTable;
            var existingInvVtbl = agent->LinkedItem.InventoryItem.VirtualTable;
            agent->LinkedItem = _linkedItem;
            agent->LinkedItem.VirtualTable = existingVtbl;
            agent->LinkedItem.InventoryItem.VirtualTable = existingInvVtbl;

            agent->ContextItemId = _contextItemId;
            if (_linkedItemNameBytes.Length > 0)
            {
                agent->LinkedItemName.SetString(_linkedItemNameBytes);
            }
        }

        if (HasQuest)
        {
            agent->LinkedQuestId = _linkedQuestId;
            if (_linkedQuestNameBytes.Length > 0)
            {
                agent->LinkedQuestName.SetString(_linkedQuestNameBytes);
            }
        }

        if (HasStatus)
        {
            agent->ContextStatusId = _contextStatusId;
            if (_contextStatusNameBytes.Length > 0)
            {
                agent->ContextStatusName.SetString(_contextStatusNameBytes);
            }
        }

        if (HasPartyFinder)
        {
            agent->LinkedPartyFinderId = _linkedPartyFinderId;
            if (_linkedPartyFinderLeaderBytes.Length > 0)
            {
                agent->LinkedPartyFinderLeaderName.SetString(_linkedPartyFinderLeaderBytes);
            }
        }
    }

    public string Describe()
    {
        var parts = new List<string>(4);
        if (HasItem) parts.Add($"itemId={CapturedItemId}, ctxItemId={_contextItemId}, nameLen={_linkedItemNameBytes.Length}");
        if (HasQuest) parts.Add($"questId={_linkedQuestId}");
        if (HasStatus) parts.Add($"statusId={_contextStatusId}");
        if (HasPartyFinder) parts.Add($"pfId={_linkedPartyFinderId}");
        return parts.Count > 0 ? string.Join(", ", parts) : "none";
    }
}
