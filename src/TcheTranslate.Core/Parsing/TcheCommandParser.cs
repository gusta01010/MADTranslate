namespace TcheTranslate.Core.Parsing;

public enum TcheSubcommandKind
{
    OpenWindow,
    Enable,
    Disable,
    Toggle,
    SetLanguage,
    SetMode,
    SetStyle,
    Help,
    Invalid
}

public sealed record ParsedTcheCommand(TcheSubcommandKind Kind, string Argument = "", string? Error = null);

/// <summary>
/// Parses slash command arguments passed to <c>/tche</c>.
/// </summary>
public static class TcheCommandParser
{
    public static ParsedTcheCommand Parse(string? rawArgs)
    {
        if (string.IsNullOrWhiteSpace(rawArgs))
        {
            return new ParsedTcheCommand(TcheSubcommandKind.OpenWindow);
        }

        var trimmed = rawArgs.Trim();
        var spaceIndex = trimmed.IndexOf(' ');
        var verb = spaceIndex < 0 ? trimmed : trimmed[..spaceIndex];
        var argument = spaceIndex < 0 ? string.Empty : trimmed[(spaceIndex + 1)..].Trim();

        return verb.ToLowerInvariant() switch
        {
            "on" or "enable" => new ParsedTcheCommand(TcheSubcommandKind.Enable),
            "off" or "disable" => new ParsedTcheCommand(TcheSubcommandKind.Disable),
            "toggle" => new ParsedTcheCommand(TcheSubcommandKind.Toggle),
            "help" or "?" => new ParsedTcheCommand(TcheSubcommandKind.Help),
            "lang" or "language" => string.IsNullOrWhiteSpace(argument)
                ? new ParsedTcheCommand(TcheSubcommandKind.Invalid, Error: "Usage: /tche lang <target language>")
                : new ParsedTcheCommand(TcheSubcommandKind.SetLanguage, argument),
            "mode" => ParseMode(argument),
            "style" or "preset" => string.IsNullOrWhiteSpace(argument)
                ? new ParsedTcheCommand(TcheSubcommandKind.Invalid, Error: "Usage: /tche style <preset name | none>")
                : new ParsedTcheCommand(TcheSubcommandKind.SetStyle, argument),
            _ => new ParsedTcheCommand(TcheSubcommandKind.Invalid, Error: $"Unknown subcommand '{verb}'. Use /tche help.")
        };
    }

    private static ParsedTcheCommand ParseMode(string argument)
    {
        return argument.ToLowerInvariant() switch
        {
            "translate" or "tl" => new ParsedTcheCommand(TcheSubcommandKind.SetMode, "translate"),
            "grammar" or "grammarfix" or "fix" or "grammarly" => new ParsedTcheCommand(TcheSubcommandKind.SetMode, "grammar"),
            "enhance" or "style" or "polish" => new ParsedTcheCommand(TcheSubcommandKind.SetMode, "enhance"),
            _ => new ParsedTcheCommand(TcheSubcommandKind.Invalid, Error: "Usage: /tche mode translate | grammar | enhance")
        };
    }
}
