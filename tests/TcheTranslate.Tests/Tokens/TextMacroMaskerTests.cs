using TcheTranslate.Core.Tokens;
using Xunit;

namespace TcheTranslate.Tests.Tokens;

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
}
