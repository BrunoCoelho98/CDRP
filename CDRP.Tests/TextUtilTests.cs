using CDRP.Core.Detection;

namespace CDRP.Tests;

public class TextUtilTests
{
    [Theory]
    [InlineData("Umineko no Naku Koro ni ~Rondó~ (8.2b r3978)", "Umineko no Naku Koro ni ~Rondó")]
    [InlineData("WHITE ALBUM : Memories like Falling Snow [ver 1.0]", "WHITE ALBUM : Memories like Falling Snow")]
    [InlineData("Summer Pockets v1.02", "Summer Pockets")]
    [InlineData("【体験版】サクラノ詩", "サクラノ詩")]
    public void CleanTitle_strips_versions_and_brackets(string input, string expected) =>
        Assert.Equal(expected, TextUtil.CleanTitle(input));

    [Fact]
    public void TitleCandidates_adds_the_leading_segment()
    {
        var c = TextUtil.TitleCandidates("Summer Pockets - Chapter 1 (v1.0)");
        Assert.Equal(new[] { "Summer Pockets - Chapter 1", "Summer Pockets" }, c);
    }

    [Theory]
    [InlineData("Summer Pockets", "summer pockets", 1.0)]
    [InlineData("Fate/stay night", "Fate stay night", 1.0)]
    public void Similarity_exact(string a, string b, double expected) =>
        Assert.Equal(expected, TextUtil.Similarity(a, b), 3);

    [Fact]
    public void Similarity_of_contained_title_depends_on_coverage()
    {
        var partial = TextUtil.Similarity("Umineko", "Umineko no Naku Koro ni");
        Assert.InRange(partial, 0.7, 0.8);
        Assert.True(TextUtil.Similarity("Summer Pockets", "Summer Pockets!") > 0.95);
        Assert.True(TextUtil.Similarity("Untitled", "Untitled - Notepad - very long window title") < 0.75);
    }

    [Fact]
    public void Similarity_is_low_for_unrelated_titles()
    {
        Assert.True(TextUtil.Similarity("Summer Pockets", "Clannad") < 0.3);
        Assert.True(TextUtil.Similarity("ab", "a") == 0);
    }

    [Fact]
    public void TruncateUtf8_respects_byte_limit_and_characters()
    {
        var s = new string('あ', 100); // 3 bytes each
        var t = TextUtil.TruncateUtf8(s, 128);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(t) <= 128);
        Assert.EndsWith("…", t);
        Assert.Equal("short", TextUtil.TruncateUtf8("short", 128));
    }
}
