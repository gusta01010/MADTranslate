using MADTranslate.Core.Tokens;
using Xunit;

namespace MADTranslate.Tests.Tokens;

public sealed class TextMacroMaskerTests
{
    private readonly TextMacroMasker _masker = new();

    [Fact]
    public void MaskAndRestore_PreservesMultipleFfxivMacros()
    {
        var input = "stack em <t> aqui <pos> <se.1>";
        var masked = _masker.Mask(input);

        Assert.True(masked.HasTranslatableText);
        Assert.Equal("stack em ⟦0⟧ aqui ⟦1⟧ ⟦2⟧", masked.MaskedText);
        Assert.Equal(3, masked.Tokens.Count);

        var restored = _masker.Restore("stack on ⟦0⟧ here ⟦1⟧ ⟦2⟧", masked.Tokens);
        Assert.Equal("stack on <t> here <pos> <se.1>", restored);
    }

    [Fact]
    public void Mask_RespectsStartIndex_ForChainingAfterSeStringPayloads()
    {
        var masked = _masker.Mask("olha <pos> <se.6>", startIndex: 2);

        Assert.Equal("olha ⟦2⟧ ⟦3⟧", masked.MaskedText);
        Assert.Equal(2, masked.Tokens[0].Index);
        Assert.Equal(3, masked.Tokens[1].Index);

        var restored = _masker.Restore("look at ⟦2⟧ ⟦3⟧", masked.Tokens);
        Assert.Equal("look at <pos> <se.6>", restored);
    }

    [Fact]
    public void Restore_AppendsDroppedMacroTokensSafely()
    {
        var masked = _masker.Mask("cuidado <t> <se.1>");
        // Simulate an LLM dropping ⟦1⟧ and adding spaces around ⟦0⟧
        var restored = _masker.Restore("watch out ⟦ 0 ⟧", masked.Tokens);

        Assert.Equal("watch out <t> <se.1>", restored);
    }

    [Theory]
    [InlineData("<pos> <se.1>")]
    [InlineData("<item>")]
    [InlineData("⟦0⟧")]
    [InlineData("  <t>   <flag>  ")]
    public void Mask_DetectsNoTranslatableText_WhenOnlyMacrosOrPlaceholders(string input)
    {
        var masked = _masker.Mask(input);
        Assert.False(masked.HasTranslatableText);
    }

    [Fact]
    public void MaskAndRestore_PreservesLinkedItemMacro()
    {
        var input = "quanto custa <item>?";
        var masked = _masker.Mask(input);

        Assert.True(masked.HasTranslatableText);
        Assert.Equal("quanto custa ⟦0⟧?", masked.MaskedText);
        Assert.Equal("how much is <item>?", _masker.Restore("how much is ⟦0⟧?", masked.Tokens));
    }

    [Fact]
    public void Mask_HandlesRecastAndPartyNumberMacros()
    {
        var input = "curando <2> sem <recast.Benediction>";
        var masked = _masker.Mask(input);

        Assert.Equal("curando ⟦0⟧ sem ⟦1⟧", masked.MaskedText);
        Assert.Equal("healing <2> without <recast.Benediction>", _masker.Restore("healing ⟦0⟧ without ⟦1⟧", masked.Tokens));
    }

    [Theory]
    [InlineData("ebaaa :>", "ebaaa ⟦0⟧", ":>")]
    [InlineData("o/ pessoal", "⟦0⟧ pessoal", "o/")]
    [InlineData("muito bom :D", "muito bom ⟦0⟧", ":D")]
    [InlineData("socorro >.<", "socorro ⟦0⟧", ">.<")]
    [InlineData("rico $_$", "rico ⟦0⟧", "$_$")]
    [InlineData("adoro :3", "adoro ⟦0⟧", ":3")]
    [InlineData("parabens (muito bom :D)", "parabens (muito bom ⟦0⟧)", ":D")]
    public void MaskAndRestore_PreservesEmoticonsVerbatim(string input, string expectedMasked, string expectedEmoticon)
    {
        var masked = _masker.Mask(input);

        Assert.True(masked.HasTranslatableText);
        Assert.Equal(expectedMasked, masked.MaskedText);
        Assert.Equal(expectedEmoticon, Assert.Single(masked.Tokens).OriginalValue);
        Assert.Equal(input, _masker.Restore(masked.MaskedText, masked.Tokens));
    }

    [Theory]
    [InlineData("encontro as 10:30")]
    [InlineData("veja https://example.com")]
    [InlineData("ratio 1:2 e 3:4")]
    public void Mask_DoesNotMaskTimesUrlsOrRatiosAsEmoticons(string input)
    {
        var masked = _masker.Mask(input);

        Assert.Empty(masked.Tokens);
        Assert.Equal(input, masked.MaskedText);
    }

    [Fact]
    public void Mask_MixesMacrosAndEmoticonsInOrder()
    {
        var input = "o/ galera <pos> :D";
        var masked = _masker.Mask(input);

        Assert.Equal("⟦1⟧ galera ⟦0⟧ ⟦2⟧", masked.MaskedText);
        Assert.Equal("o/ everyone <pos> :D", _masker.Restore("⟦1⟧ everyone ⟦0⟧ ⟦2⟧", masked.Tokens));
    }

    [Fact]
    public void Mask_DetectsNoTranslatableText_WhenOnlyEmoticons()
    {
        var masked = _masker.Mask(":> :D");
        Assert.False(masked.HasTranslatableText);
    }

    [Fact]
    public void Mask_LeavesEmoticonsUnmasked_WhenMaskEmoticonsIsFalse_WhileStillMaskingMacros()
    {
        var masked = _masker.Mask("hii <t> :D", maskEmoticons: false);

        Assert.True(masked.HasTranslatableText);
        Assert.Equal("hii ⟦0⟧ :D", masked.MaskedText);
        Assert.Equal("<t>", Assert.Single(masked.Tokens).OriginalValue);
    }
}
