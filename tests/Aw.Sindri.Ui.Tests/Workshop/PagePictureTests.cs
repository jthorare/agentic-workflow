using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 7048: a picture that would show black is never sent.</summary>
[Lane(TestLane.Unit)]
public sealed class PagePictureTests
{
    [Fact]
    public void A_black_picture_shows_nothing() => Assert.True(PagePictures.Of(ground: 0).IsBlank);

    [Fact]
    public void A_black_picture_with_a_thin_bright_edge_shows_nothing() => Assert.True(PagePictures.Of(ground: 2, others: 40).IsBlank);

    [Fact]
    public void A_picture_of_one_colour_shows_nothing() => Assert.True(PagePictures.Of(ground: 255).IsBlank);

    [Fact]
    public void A_picture_without_pixels_or_without_a_file_shows_nothing()
    {
        Assert.True(new PagePicture(new byte[] { 1 }, default).IsBlank);
        Assert.True((PagePictures.Of(ground: 255, others: 500, other: 0) with { Png = default }).IsBlank);
    }

    [Fact]
    public void A_picture_that_is_all_see_through_shows_nothing()
    {
        var pixels = Enumerable.Range(0, 400).Select(static i => (byte)(i % 4 == 3 ? 0 : i % 200)).ToArray();

        Assert.True(new PagePicture(new byte[] { 1 }, pixels).IsBlank);
    }

    [Fact]
    public void A_page_with_text_shows_something()
    {
        Assert.False(PagePictures.Of(ground: 255, others: 300, other: 0).IsBlank);
        Assert.False(PagePictures.Of(ground: 0, others: 300).IsBlank);
    }
}
