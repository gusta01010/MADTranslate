using System;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using MADTranslate.Core.Context;
using MADTranslate.Core.Models;
using MADTranslate.Plugin.Services;

namespace MADTranslate.Plugin.Game;

/// <summary>
/// Strictly read-only listener for IChatGui.ChatMessage that buffers recent messages
/// in a single unified in-memory ring buffer tagged by channel (and marking local player lines)
/// so outgoing Translate and Enhance requests understand the live conversation across channels.
/// Zero inbound translation, printing, or disk logging.
/// </summary>
public sealed class ChatContextListener : IDisposable
{
    private readonly Configuration _config;
    private readonly ChannelChatContextBuffer _buffer;
    private bool _disposed;

    public ChatContextListener(Configuration config, ChannelChatContextBuffer buffer)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));

        PluginServices.ChatGui.ChatMessage += OnChatMessage;
    }

    private void OnChatMessage(IHandleableChatMessage chatMessage)
    {
        if (_disposed || _config.ContextMessageCount <= 0)
        {
            return;
        }

        var channel = MapChatType(chatMessage.LogKind);
        if (channel is null)
        {
            return;
        }

        var text = chatMessage.OriginalMessage.ExtractText();
        if (string.IsNullOrWhiteSpace(text) || text.StartsWith("[MADTranslate", StringComparison.Ordinal))
        {
            return;
        }

        var sender = chatMessage.OriginalSender.ExtractText();
        var localName = PluginServices.ObjectTable.LocalPlayer?.Name.TextValue;
        var isLocalPlayer = chatMessage.LogKind == XivChatType.TellOutgoing ||
                            (!string.IsNullOrWhiteSpace(localName) &&
                             !string.IsNullOrWhiteSpace(sender) &&
                             sender.Equals(localName, StringComparison.OrdinalIgnoreCase));

        if (chatMessage.LogKind == XivChatType.TellOutgoing && !string.IsNullOrWhiteSpace(sender))
        {
            sender = $"To {sender}";
        }

        _buffer.Add(channel.Value, sender, text, isLocalPlayer);
    }

    public static ChatChannel? MapChatType(XivChatType chatType) => chatType switch
    {
        XivChatType.Say => ChatChannel.Say,
        XivChatType.Shout => ChatChannel.Shout,
        XivChatType.Yell => ChatChannel.Yell,
        XivChatType.TellIncoming or XivChatType.TellOutgoing => ChatChannel.Tell,
        XivChatType.Party or XivChatType.CrossParty => ChatChannel.Party,
        XivChatType.Alliance => ChatChannel.Alliance,
        XivChatType.FreeCompany => ChatChannel.FreeCompany,
        XivChatType.NoviceNetwork => ChatChannel.NoviceNetwork,
        XivChatType.CustomEmote => ChatChannel.Emote,
        XivChatType.Ls1 => ChatChannel.Linkshell1,
        XivChatType.Ls2 => ChatChannel.Linkshell2,
        XivChatType.Ls3 => ChatChannel.Linkshell3,
        XivChatType.Ls4 => ChatChannel.Linkshell4,
        XivChatType.Ls5 => ChatChannel.Linkshell5,
        XivChatType.Ls6 => ChatChannel.Linkshell6,
        XivChatType.Ls7 => ChatChannel.Linkshell7,
        XivChatType.Ls8 => ChatChannel.Linkshell8,
        XivChatType.CrossLinkShell1 => ChatChannel.CrossWorldLinkshell1,
        XivChatType.CrossLinkShell2 => ChatChannel.CrossWorldLinkshell2,
        XivChatType.CrossLinkShell3 => ChatChannel.CrossWorldLinkshell3,
        XivChatType.CrossLinkShell4 => ChatChannel.CrossWorldLinkshell4,
        XivChatType.CrossLinkShell5 => ChatChannel.CrossWorldLinkshell5,
        XivChatType.CrossLinkShell6 => ChatChannel.CrossWorldLinkshell6,
        XivChatType.CrossLinkShell7 => ChatChannel.CrossWorldLinkshell7,
        XivChatType.CrossLinkShell8 => ChatChannel.CrossWorldLinkshell8,
        _ => null
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PluginServices.ChatGui.ChatMessage -= OnChatMessage;
    }
}
