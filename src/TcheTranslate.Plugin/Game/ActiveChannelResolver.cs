using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using TcheTranslate.Core.Models;

namespace TcheTranslate.Plugin.Game;

/// <summary>
/// Resolves FFXIV's active chat channel from RaptureShellModule.ChatType when the player
/// types plain text without an explicit slash command prefix.
/// </summary>
public static class ActiveChannelResolver
{
    public static unsafe ChatChannel ResolveCurrent()
    {
        var rsm = RaptureShellModule.Instance();
        if (rsm == null)
        {
            return ChatChannel.ActiveDefault;
        }

        return FromChatType(rsm->ChatType);
    }

    public static ChatChannel FromChatType(int chatType) => chatType switch
    {
        1 => ChatChannel.Say,
        2 => ChatChannel.Shout,
        3 => ChatChannel.Tell,
        4 => ChatChannel.Party,
        5 => ChatChannel.FreeCompany,
        6 => ChatChannel.Linkshell1,
        7 => ChatChannel.Linkshell2,
        8 => ChatChannel.Linkshell3,
        9 => ChatChannel.Linkshell4,
        10 => ChatChannel.Linkshell5,
        11 => ChatChannel.Linkshell6,
        12 => ChatChannel.Linkshell7,
        13 => ChatChannel.Linkshell8,
        14 => ChatChannel.Alliance,
        15 => ChatChannel.Yell,
        16 => ChatChannel.NoviceNetwork,
        17 => ChatChannel.CrossWorldLinkshell1,
        18 => ChatChannel.CrossWorldLinkshell2,
        19 => ChatChannel.CrossWorldLinkshell3,
        20 => ChatChannel.CrossWorldLinkshell4,
        21 => ChatChannel.CrossWorldLinkshell5,
        22 => ChatChannel.CrossWorldLinkshell6,
        23 => ChatChannel.CrossWorldLinkshell7,
        24 => ChatChannel.CrossWorldLinkshell8,
        _ => ChatChannel.ActiveDefault
    };
}
