namespace MADTranslate.Core.Parsing;

public enum MadSubcommandKind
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

public sealed record ParsedMadCommand(MadSubcommandKind Kind, string Argument = "", string? Error = null);

/// <summary>
/// Parses slash command arguments passed to <c>/mad</c>.
/// </summary>
public static class MadCommandParser
{
    public static ParsedMadCommand Parse(string? rawArgs)
    {
        if (string.IsNullOrWhiteSpace(rawArgs))
        {
            return new ParsedMadCommand(MadSubcommandKind.OpenWindow);
        }

        var trimmed = rawArgs.Trim();
        var spaceIndex = trimmed.IndexOf(' ');
        var verb = spaceIndex < 0 ? trimmed : trimmed[..spaceIndex];
        var argument = spaceIndex < 0 ? string.Empty : trimmed[(spaceIndex + 1)..].Trim();

        return verb.ToLowerInvariant() switch
        {
            "on" or "enable" => new ParsedMadCommand(MadSubcommandKind.Enable),
            "off" or "disable" => new ParsedMadCommand(MadSubcommandKind.Disable),
            "toggle" => new ParsedMadCommand(MadSubcommandKind.Toggle),
            "help" or "?" => new ParsedMadCommand(MadSubcommandKind.Help),
            "lang" or "language" => string.IsNullOrWhiteSpace(argument)
                ? new ParsedMadCommand(MadSubcommandKind.Invalid, Error: "Usage: /mad lang <target language>")
                : new ParsedMadCommand(MadSubcommandKind.SetLanguage, argument),
            "mode" => ParseMode(argument),
            "style" or "preset" => string.IsNullOrWhiteSpace(argument)
                ? new ParsedMadCommand(MadSubcommandKind.Invalid, Error: "Usage: /mad style <preset name | none>")
                : new ParsedMadCommand(MadSubcommandKind.SetStyle, argument),
            _ => new ParsedMadCommand(MadSubcommandKind.Invalid, Error: $"Unknown subcommand '{verb}'. Use /mad help.")
        };
    }

    private static ParsedMadCommand ParseMode(string argument)
    {
        return argument.ToLowerInvariant() switch
        {
            "translate" or "tl" => new ParsedMadCommand(MadSubcommandKind.SetMode, "translate"),
            "grammar" or "grammarfix" or "fix" or "grammarly" => new ParsedMadCommand(MadSubcommandKind.SetMode, "grammar"),
            "enhance" or "style" or "polish" => new ParsedMadCommand(MadSubcommandKind.SetMode, "enhance"),
            _ => new ParsedMadCommand(MadSubcommandKind.Invalid, Error: "Usage: /mad mode translate | grammar | enhance")
        };
    }
}
