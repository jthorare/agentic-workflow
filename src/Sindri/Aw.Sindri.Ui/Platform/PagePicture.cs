namespace Aw.Sindri.Ui.Platform;

/// <summary>A picture of the page: the file to send, and its pixels to look at first.</summary>
/// <param name="Png">The PNG file.</param>
/// <param name="Pixels">The same picture as four bytes a pixel, in any order of the colours, with no gap between the lines.</param>
public sealed record PagePicture(ReadOnlyMemory<byte> Png, ReadOnlyMemory<byte> Pixels)
{
    private const int PixelBytes = 4;
    private const int Dark = 6;
    private const int OneIn = 200;

    /// <summary>
    /// True when it shows nothing: one colour, or black but for a two-hundredth of it. Our usual way to take a picture draws the page's area black (issue 6114),
    /// and a wrong "nothing" only costs the picture, so a page that is almost all black counts too.
    /// </summary>
    public bool IsBlank
    {
        get
        {
            var pixels = Pixels.Span;
            var count = pixels.Length / PixelBytes;
            if (Png.Length == 0 || count == 0)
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
    }

    // the fourth byte is how solid the pixel is
    private static bool IsLit(ReadOnlySpan<byte> pixel) => pixel[3] > Dark && (pixel[0] > Dark || pixel[1] > Dark || pixel[2] > Dark);
}
