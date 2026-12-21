using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using TcheTranslate.Core.Parsing;
using TcheTranslate.Core.Tokens;

namespace TcheTranslate.Plugin.Game;

public sealed record MaskedPayloadGroup(int Index, string Placeholder, IReadOnlyList<Payload> Payloads);

public sealed record SeStringMaskResult(
    string PlainTextWithPlaceholders,
    IReadOnlyList<MaskedPayloadGroup> PayloadGroups,
    bool HasBinaryPayloads);

/// <summary>
/// Masks binary FFXIV SeString payloads (Auto-Translate, Item/Map/Player/Quest links, Icons)
/// into neutral placeholders (⟦0⟧, ⟦1⟧, ...) so LLMs never corrupt game links, and restores
/// them cleanly into a valid SeString byte buffer respecting FFXIV's 500-byte limit.
/// </summary>
public sealed partial class SeStringMasker
{
    private const byte StxMarker = 0x02;

    public SeStringMaskResult Mask(ReadOnlySpan<byte> rawBytes)
    {
        if (rawBytes.IsEmpty)
        {
            return new SeStringMaskResult(string.Empty, Array.Empty<MaskedPayloadGroup>(), false);
        }

        // Fast path: pure UTF-8 text without any SeString binary payload markers
        if (rawBytes.IndexOf(StxMarker) < 0)
        {
            var plain = Encoding.UTF8.GetString(rawBytes);
            return new SeStringMaskResult(plain, Array.Empty<MaskedPayloadGroup>(), false);
        }

        var seString = SeString.Parse(rawBytes);
        var sb = new StringBuilder();
        var groups = new List<MaskedPayloadGroup>();
        var payloads = seString.Payloads;

        var i = 0;
        while (i < payloads.Count)
        {
            var current = payloads[i];

            if (current is TextPayload textPayload)
            {
                sb.Append(textPayload.Text);
                i++;
                continue;
            }

            var groupPayloads = new List<Payload> { current };
            i++;

            // Group clickable link openers (Item, Map, Player, Quest, Status, PF) through their LinkTerminator
            if (IsLinkOpener(current))
            {
                while (i < payloads.Count)
                {
                    var next = payloads[i++];
                    groupPayloads.Add(next);
                    if (IsLinkTerminator(next))
                    {
                        break;
                    }
                }
            }

            var index = groups.Count;
            var placeholder = TextMacroMasker.FormatPlaceholder(index);
            groups.Add(new MaskedPayloadGroup(index, placeholder, groupPayloads));
            sb.Append(placeholder);
        }

        return new SeStringMaskResult(sb.ToString(), groups, groups.Count > 0);
    }

    /// <summary>
    /// Combines command prefix + translated body and restores any masked binary SeString payloads,
    /// enforcing FFXIV's 500-byte encoded ceiling without corrupting binary payloads or UTF-8 runes.
    /// </summary>
    public byte[] RestoreToEncodedBytes(
        string commandPrefix,
        string translatedBody,
        SeStringMaskResult maskResult,
        int maxBytes = Utf8ChatSanitizer.MaxChatBytes,
        bool normalizeForFfxivFont = false)
    {
        if (!maskResult.HasBinaryPayloads)
        {
            var combined = Utf8ChatSanitizer.SanitizeAndCombine(commandPrefix, translatedBody, maxBytes, normalizeForFfxivFont);
            return Encoding.UTF8.GetBytes(combined);
        }

        var cleanPrefix = Utf8ChatSanitizer.SanitizeSingleLine(commandPrefix, trim: false);
        var cleanBody = Utf8ChatSanitizer.SanitizeSingleLine(translatedBody, trim: true);
        if (normalizeForFfxivFont)
        {
            cleanBody = Utf8ChatSanitizer.NormalizeForFfxivFont(cleanBody);
        }
        var fullText = $"{cleanPrefix}{cleanBody}";

        var lookup = new Dictionary<int, MaskedPayloadGroup>(maskResult.PayloadGroups.Count);
        foreach (var group in maskResult.PayloadGroups)
        {
            lookup[group.Index] = group;
        }

        var usedIndices = new HashSet<int>();
        var segments = new List<(bool IsText, string Text, IReadOnlyList<Payload>? Payloads)>();

        var lastPos = 0;
        foreach (Match match in PlaceholderRegex().Matches(fullText))
        {
            if (match.Index > lastPos)
            {
                segments.Add((true, fullText[lastPos..match.Index], null));
            }

            if (int.TryParse(match.Groups[1].Value, out var idx) && lookup.TryGetValue(idx, out var group))
            {
                segments.Add((false, string.Empty, group.Payloads));
                usedIndices.Add(idx);
            }
            else
            {
                segments.Add((true, match.Value, null));
            }

            lastPos = match.Index + match.Length;
        }

        if (lastPos < fullText.Length)
        {
            segments.Add((true, fullText[lastPos..], null));
        }

        // Safely append any binary payload group that the LLM accidentally dropped
        foreach (var group in maskResult.PayloadGroups)
        {
            if (!usedIndices.Contains(group.Index))
            {
                if (segments.Count > 0)
                {
                    segments.Add((true, " ", null));
                }

                segments.Add((false, string.Empty, group.Payloads));
            }
        }

        // Assemble SeString while staying strictly within maxBytes
        var outputPayloads = new List<Payload>();
        var usedBytes = 0;

        foreach (var (isText, text, payloads) in segments)
        {
            if (usedBytes >= maxBytes)
            {
                break;
            }

            if (isText)
            {
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                var remaining = maxBytes - usedBytes;
                var truncated = Utf8ChatSanitizer.TruncateUtf8(text, remaining);
                if (!string.IsNullOrEmpty(truncated))
                {
                    outputPayloads.Add(new TextPayload(truncated));
                    usedBytes += Encoding.UTF8.GetByteCount(truncated);
                }
            }
            else if (payloads is not null)
            {
                var groupSeString = new SeString(new List<Payload>(payloads));
                var groupBytes = groupSeString.Encode().Length;
                if (usedBytes + groupBytes <= maxBytes)
                {
                    outputPayloads.AddRange(payloads);
                    usedBytes += groupBytes;
                }
            }
        }

        return new SeString(outputPayloads).Encode();
    }

    /// <summary>
    /// Replaces numeric placeholders (⟦0⟧, ⟦1⟧, ...) with human-readable labels for
    /// local chat preview, history UI, and optional debug logging.
    /// </summary>
    public string FormatReadableText(string text, SeStringMaskResult maskResult)
    {
        if (!maskResult.HasBinaryPayloads || string.IsNullOrEmpty(text))
        {
            return text;
        }

        var lookup = new Dictionary<int, string>(maskResult.PayloadGroups.Count);
        foreach (var group in maskResult.PayloadGroups)
        {
            lookup[group.Index] = DescribeGroup(group.Payloads);
        }

        return PlaceholderRegex().Replace(text, match =>
        {
            if (int.TryParse(match.Groups[1].Value, out var idx) && lookup.TryGetValue(idx, out var label))
            {
                return label;
            }

            return match.Value;
        });
    }

    public string DescribePayloadTypes(SeStringMaskResult maskResult)
    {
        if (!maskResult.HasBinaryPayloads)
        {
            return "none";
        }

        var names = new List<string>(maskResult.PayloadGroups.Count);
        foreach (var group in maskResult.PayloadGroups)
        {
            names.Add(group.Payloads.Count > 0 ? group.Payloads[0].GetType().Name : "Unknown");
        }

        return string.Join(",", names);
    }

    private static string DescribeGroup(IReadOnlyList<Payload> payloads)
    {
        if (payloads.Count == 0)
        {
            return "[Payload]";
        }

        return payloads[0] switch
        {
            AutoTranslatePayload atp when !string.IsNullOrWhiteSpace(atp.Text) => atp.Text,
            AutoTranslatePayload => "[Auto-Translate]",
            ItemPayload ip when !string.IsNullOrWhiteSpace(ip.DisplayName) => $"[Item: {ip.DisplayName}]",
            ItemPayload => "[Item]",
            MapLinkPayload mp when !string.IsNullOrWhiteSpace(mp.PlaceName) => $"[Map: {mp.PlaceName} {mp.CoordinateString}]",
            MapLinkPayload => "[Map]",
            PlayerPayload pp when !string.IsNullOrWhiteSpace(pp.DisplayedName) => $"[Player: {pp.DisplayedName}]",
            PlayerPayload => "[Player]",
            QuestPayload => "[Quest]",
            StatusPayload => "[Status]",
            PartyFinderPayload => "[PF]",
            _ => "[Link]"
        };
    }

    private static bool IsLinkOpener(Payload payload) =>
        payload is ItemPayload
            or MapLinkPayload
            or PlayerPayload
            or QuestPayload
            or StatusPayload
            or PartyFinderPayload;

    private static bool IsLinkTerminator(Payload payload) =>
        payload is RawPayload raw && raw.Data.AsSpan().SequenceEqual(RawPayload.LinkTerminator.Data);

    [GeneratedRegex(@"⟦\s*(\d+)\s*⟧", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();
}
