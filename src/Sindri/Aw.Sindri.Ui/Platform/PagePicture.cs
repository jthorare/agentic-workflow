namespace Aw.Sindri.Ui.Platform;

/// <summary>A picture of the page: the file to send, and its pixels to look at first.</summary>
/// <param name="Png">The PNG file.</param>
/// <param name="Pixels">The same picture as four bytes a pixel, in any order of the colours, with no gap between the lines.</param>
public sealed record PagePicture(ReadOnlyMemory<byte> Png, ReadOnlyMemory<byte> Pixels)
{
    private const int PixelBytes = 4;
    private const int Dark = 6;
    private const int OneIn = 200;

    /// <summary>Makes the picture to send: the pixels of a page with a frame round the marked part. It asks first whether they show a page at all, because the frame would hide that they don't.</summary>
    /// <param name="pixels">The page, as blue, green, red and how solid, with no gap between the lines. The frame is drawn into them.</param>
    /// <param name="width">How many pixels a line has. A display that draws two pixels for one gives twice as many, and the frame stays as wide to the eye.</param>
    /// <param name="marked">Where the marked part stands.</param>
    /// <returns>The picture, or null when it shows nothing.</returns>
    public static PagePicture? Of(byte[] pixels, int width, PartBox marked)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || pixels.Length == 0 || pixels.Length % (width * PixelBytes) != 0 || ShowsNothing(pixels))
        {
            return null;
        }

        PartFrame.Draw(pixels, width, marked);
        return new PagePicture(PngFile.Of(pixels, width), pixels);
    }

    /// <summary>
    /// True when it shows nothing: one colour, or black but for a two-hundredth of it. Our usual way to take a picture draws the page's area black (issue 6114),
    /// and a wrong "nothing" only costs the picture, so a page that is almost all black counts too.
    /// </summary>
    public bool IsBlank => Png.Length == 0 || ShowsNothing(Pixels.Span);

    private static bool ShowsNothing(ReadOnlySpan<byte> pixels)
    {
        var count = pixels.Length / PixelBytes;
        if (count == 0)
        {
            return true;
        }

        var first = pixels[..PixelBytes];
        var (lit, differs) = (0, false);
        for (var i = 0; i < count; i++)
        {
            var pixel = pixels.Slice(i * PixelBytes, PixelBytes);
            differs |= !pixel.SequenceEqual(first);
            lit += IsLit(pixel) ? 1 : 0;
        }

        return !differs || lit * (long)OneIn < count;
    }

    // the fourth byte is how solid the pixel is
    private static bool IsLit(ReadOnlySpan<byte> pixel) => pixel[3] > Dark && (pixel[0] > Dark || pixel[1] > Dark || pixel[2] > Dark);
}
