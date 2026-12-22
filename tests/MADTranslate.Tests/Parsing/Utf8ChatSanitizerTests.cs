using System.Text;
using MADTranslate.Core.Parsing;
using Xunit;

namespace MADTranslate.Tests.Parsing;

public sealed class Utf8ChatSanitizerTests
{
    [Fact]
    public void SanitizeSingleLine_StripsNullsAndCollapsesNewlines()
    {
        var result = Utf8ChatSanitizer.SanitizeSingleLine("hello\r\nworld\0\n\t!");
        Assert.Equal("hello world !", result);
    }

    [Fact]
    public void SanitizeAndCombine_Respects500ByteLimit_WithPrefix()
    {
        var prefix = "/p ";
        var longBody = new string('a', 600);

        var combined = Utf8ChatSanitizer.SanitizeAndCombine(prefix, longBody);

        Assert.StartsWith("/p ", combined);
        Assert.Equal(500, Encoding.UTF8.GetByteCount(combined));
    }

    [Fact]
    public void TruncateUtf8_DoesNotSplitMultiByteCharacters()
    {
        // Each 'ç' is 2 UTF-8 bytes; each 'あ' is 3 UTF-8 bytes; '😀' is 4 UTF-8 bytes
        var text = "ççあ😀"; // 2 + 2 + 3 + 4 = 11 bytes

        Assert.Equal("ççあ", Utf8ChatSanitizer.TruncateUtf8(text, 10));
        Assert.Equal("çç", Utf8ChatSanitizer.TruncateUtf8(text, 6));
        Assert.Equal("ççあ😀", Utf8ChatSanitizer.TruncateUtf8(text, 11));
    }

    [Fact]
    public void NormalizeForFfxivFont_ConvertsEsperantoLatinExtendedChars()
    {
        var input = "Ĉu vi parolas tion? :d kie aĉetis tiun elegantan vestaĵon? o.o Ĝis baldaŭ ŝi ĥoro";
        var normalized = Utf8ChatSanitizer.NormalizeForFfxivFont(input);

        Assert.Equal("Cu vi parolas tion? :d kie acetis tiun elegantan vestajon? o.o Gis baldau si horo", normalized);
    }

    [Fact]
    public void NormalizeForFfxivFont_ConvertsPolishTurkishSmartPunctuation()
    {
        var input = "“Cześć, Łódź!” — ‘İstanbul’da güzel şölen…";
        var normalized = Utf8ChatSanitizer.NormalizeForFfxivFont(input);

        Assert.Equal("\"Czesc, Lódz!\" - 'Istanbul'da güzel sölen...", normalized);
    }

    [Fact]
    public void NormalizeForFfxivFont_PreservesLatin1AndJapaneseAndComposesNfd()
    {
        // Includes decomposed NFD 'e' + U+0301 which should compose cleanly into precomposed 'é'
        var input = "Ação no caf\u0065\u0301! ¡Hola niño! こんにちは、世界！";
        var normalized = Utf8ChatSanitizer.NormalizeForFfxivFont(input);

        Assert.Equal("Ação no café! ¡Hola niño! こんにちは、世界！", normalized);
    }

    [Fact]
    public void SanitizeAndCombine_NormalizesWhenEnabled()
    {
        var result = Utf8ChatSanitizer.SanitizeAndCombine(
            "/s ",
            "kie aĉetis tiun vestaĵon…",
            normalizeForFfxivFont: true);

        Assert.Equal("/s kie acetis tiun vestajon...", result);
    }

    [Fact]
    public void SplitForChat_SplitsOnWordBoundariesAndPreservesPrefix()
    {
        var chunks = Utf8ChatSanitizer.SplitForChat("/p ", "one two three four five six", maxBytes: 15);

        Assert.True(chunks.Count >= 2);
        foreach (var chunk in chunks)
        {
            Assert.StartsWith("/p ", chunk);
            Assert.True(Encoding.UTF8.GetByteCount(chunk) <= 15);
        }

        var rejoined = string.Join(' ', chunks.Select(c => c[3..]));
        Assert.Equal("one two three four five six", rejoined);
    }

    [Fact]
    public void SanitizeSingleLine_StripsZeroWidthFormatCharacters()
    {
        var input = "he\u200Bllo\u200C wo\u200Drld\u2060\uFEFF!";
        var result = Utf8ChatSanitizer.SanitizeSingleLine(input);
        Assert.Equal("hello world!", result);
    }

    [Fact]
    public void NormalizeForFfxivFont_StripsColorEmojisVariationSelectorsAndUnassignedPua_WhilePreservingFfxivIcons()
    {
        // 😂 (U+1F602), 🔥 (U+1F525), ❤️ (U+2764 + U+FE0F), unassigned PUA (U+E005, U+E0F5),
        // zero-width space (U+200B), and active FFXIV HQ/Gil icons (U+E03C, U+E049).
        var input = "gg😂🔥\u2764\uFE0F \uE005\uE0F5\u200B \uE03C\uE049!";
        var normalized = Utf8ChatSanitizer.NormalizeForFfxivFont(input);

        Assert.Equal("gg\u2764  \uE03C\uE049!", normalized);
    }

    [Fact]
    public void SplitForChat_FallsBackToRuneBoundaries_ForLongSingleToken()
    {
        var chunks = Utf8ChatSanitizer.SplitForChat("", "あいうえお", maxBytes: 6);

        Assert.Equal(["あい", "うえ", "お"], chunks);
    }
}
