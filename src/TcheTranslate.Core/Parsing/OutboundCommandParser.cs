using TcheTranslate.Core.Models;

namespace TcheTranslate.Core.Parsing;

public enum OutboundAction
{
    PassThrough,
    BypassAndStrip,
    Translate
}

public sealed record ParsedOutboundMessage(
    OutboundAction Action,
    ChatChannel Channel,
    string CommandPrefix,
    string Body,
    string OriginalInput);

/// <summary>
/// Classifies raw FFXIV chat box input into pass-through commands, bypass messages, or translatable chat messages.
/// </summary>
public sealed class OutboundCommandParser
{
    private static readonly Dictionary<string, ChatChannel> SimpleChannelCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/s"] = ChatChannel.Say,
        ["/say"] = ChatChannel.Say,
        ["/p"] = ChatChannel.Party,
        ["/party"] = ChatChannel.Party,
        ["/a"] = ChatChannel.Alliance,
        ["/alliance"] = ChatChannel.Alliance,
        ["/fc"] = ChatChannel.FreeCompany,
        ["/freecompany"] = ChatChannel.FreeCompany,
        ["/sh"] = ChatChannel.Shout,
        ["/shout"] = ChatChannel.Shout,
        ["/y"] = ChatChannel.Yell,
        ["/yell"] = ChatChannel.Yell,
        ["/n"] = ChatChannel.NoviceNetwork,
        ["/novice"] = ChatChannel.NoviceNetwork,
        ["/r"] = ChatChannel.Reply,
        ["/reply"] = ChatChannel.Reply,
        ["/em"] = ChatChannel.Emote,
        ["/emote"] = ChatChannel.Emote,

        ["/l1"] = ChatChannel.Linkshell1,
        ["/linkshell1"] = ChatChannel.Linkshell1,
        ["/l2"] = ChatChannel.Linkshell2,
        ["/linkshell2"] = ChatChannel.Linkshell2,
        ["/l3"] = ChatChannel.Linkshell3,
        ["/linkshell3"] = ChatChannel.Linkshell3,
        ["/l4"] = ChatChannel.Linkshell4,
        ["/linkshell4"] = ChatChannel.Linkshell4,
        ["/l5"] = ChatChannel.Linkshell5,
        ["/linkshell5"] = ChatChannel.Linkshell5,
        ["/l6"] = ChatChannel.Linkshell6,
        ["/linkshell6"] = ChatChannel.Linkshell6,
        ["/l7"] = ChatChannel.Linkshell7,
        ["/linkshell7"] = ChatChannel.Linkshell7,
        ["/l8"] = ChatChannel.Linkshell8,
        ["/linkshell8"] = ChatChannel.Linkshell8,

        ["/cwl1"] = ChatChannel.CrossWorldLinkshell1,
        ["/cwlinkshell1"] = ChatChannel.CrossWorldLinkshell1,
        ["/cwl2"] = ChatChannel.CrossWorldLinkshell2,
        ["/cwlinkshell2"] = ChatChannel.CrossWorldLinkshell2,
        ["/cwl3"] = ChatChannel.CrossWorldLinkshell3,
        ["/cwlinkshell3"] = ChatChannel.CrossWorldLinkshell3,
        ["/cwl4"] = ChatChannel.CrossWorldLinkshell4,
        ["/cwlinkshell4"] = ChatChannel.CrossWorldLinkshell4,
        ["/cwl5"] = ChatChannel.CrossWorldLinkshell5,
        ["/cwlinkshell5"] = ChatChannel.CrossWorldLinkshell5,
        ["/cwl6"] = ChatChannel.CrossWorldLinkshell6,
        ["/cwlinkshell6"] = ChatChannel.CrossWorldLinkshell6,
        ["/cwl7"] = ChatChannel.CrossWorldLinkshell7,
        ["/cwlinkshell7"] = ChatChannel.CrossWorldLinkshell7,
        ["/cwl8"] = ChatChannel.CrossWorldLinkshell8,
        ["/cwlinkshell8"] = ChatChannel.CrossWorldLinkshell8,
    };

    public ParsedOutboundMessage Parse(string? rawInput, string? bypassPrefix = "!raw ")
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return new ParsedOutboundMessage(
                OutboundAction.PassThrough,
                ChatChannel.ActiveDefault,
                string.Empty,
                string.Empty,
                rawInput ?? string.Empty);
        }

        // 1. Check leading bypass prefix (e.g., "!raw /p o/" or "!raw hello")
        if (!string.IsNullOrEmpty(bypassPrefix) &&
            rawInput.StartsWith(bypassPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var stripped = rawInput[bypassPrefix.Length..];
            return new ParsedOutboundMessage(
                OutboundAction.BypassAndStrip,
                ChatChannel.ActiveDefault,
                string.Empty,
                stripped,
                rawInput);
        }

        // 2. Plain chat message without slash command -> active default channel
        if (!rawInput.StartsWith('/'))
        {
            return new ParsedOutboundMessage(
                OutboundAction.Translate,
                ChatChannel.ActiveDefault,
                string.Empty,
                rawInput,
                rawInput);
        }

        // 3. Slash command parsing
        var firstSpace = rawInput.IndexOf(' ');
        if (firstSpace < 0)
        {
            // Standalone slash command like "/p", "/fc", "/gpose", "/tche" -> pass through
            return PassThrough(rawInput);
        }

        var commandToken = rawInput[..firstSpace];
        var remainder = rawInput[(firstSpace + 1)..];

        // 3a. Tell commands: /t First Last@World <message> or /tell First Last <message>
        if (commandToken.Equals("/t", StringComparison.OrdinalIgnoreCase) ||
            commandToken.Equals("/tell", StringComparison.OrdinalIgnoreCase))
        {
            return ParseTellCommand(rawInput, commandToken, remainder, bypassPrefix);
        }

        // 3b. Standard chat channel commands
        if (!SimpleChannelCommands.TryGetValue(commandToken, out var channel))
        {
            // Non-chat command (/ac, /macro, /echo, /waymark, /tche, etc.)
            return PassThrough(rawInput);
        }

        if (string.IsNullOrWhiteSpace(remainder))
        {
            return PassThrough(rawInput);
        }

        var prefix = $"{commandToken} ";

        // Check bypass prefix after channel command (e.g., "/p !raw o/")
        if (!string.IsNullOrEmpty(bypassPrefix) &&
            remainder.StartsWith(bypassPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var strippedBody = remainder[bypassPrefix.Length..];
            return new ParsedOutboundMessage(
                OutboundAction.BypassAndStrip,
                channel,
                prefix,
                strippedBody,
                rawInput);
        }

        return new ParsedOutboundMessage(
            OutboundAction.Translate,
            channel,
            prefix,
            remainder,
            rawInput);
    }

    private static ParsedOutboundMessage ParseTellCommand(
        string rawInput,
        string commandToken,
        string remainder,
        string? bypassPrefix)
    {
        var trimmedRemainder = remainder.TrimStart();
        if (string.IsNullOrEmpty(trimmedRemainder))
        {
            return PassThrough(rawInput);
        }

        // FFXIV character names are "First Last" or "First Last@World"
        var firstNameEnd = trimmedRemainder.IndexOf(' ');
        if (firstNameEnd < 0)
        {
            return PassThrough(rawInput);
        }

        var afterFirst = trimmedRemainder[(firstNameEnd + 1)..].TrimStart();
        var lastNameEnd = afterFirst.IndexOf(' ');
        if (lastNameEnd < 0)
        {
            // Only target specified (e.g., "/t Cloud Strife@Cactuar") with no message body
            return PassThrough(rawInput);
        }

        var firstName = trimmedRemainder[..firstNameEnd];
        var lastNameAndWorld = afterFirst[..lastNameEnd];
        var body = afterFirst[(lastNameEnd + 1)..];

        if (string.IsNullOrWhiteSpace(body))
        {
            return PassThrough(rawInput);
        }

        var prefix = $"{commandToken} {firstName} {lastNameAndWorld} ";

        if (!string.IsNullOrEmpty(bypassPrefix) &&
            body.StartsWith(bypassPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return new ParsedOutboundMessage(
                OutboundAction.BypassAndStrip,
                ChatChannel.Tell,
                prefix,
                body[bypassPrefix.Length..],
                rawInput);
        }

        return new ParsedOutboundMessage(
            OutboundAction.Translate,
            ChatChannel.Tell,
            prefix,
            body,
            rawInput);
    }

    private static ParsedOutboundMessage PassThrough(string rawInput) =>
        new(OutboundAction.PassThrough, ChatChannel.ActiveDefault, string.Empty, string.Empty, rawInput);
}
