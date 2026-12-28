namespace Aw.Sindri.Ui.Platform;

/// <summary>Draws the frame round the marked part into the pixels of a page: a red line with a thin white one round it, so it shows on any colour. It stands outside the part, and all four sides stay in the picture.</summary>
internal static class PartFrame
{
    private const int PixelBytes = 4;
    private const int Unit = 400;   // one more pixel of the red line for each of these across the picture
    private const int MinLine = 3;

    /// <summary>Draws it.</summary>
    /// <param name="pixels">The page, as blue, green, red and how solid.</param>
    /// <param name="width">How many pixels a line has.</param>
    /// <param name="marked">Where the part stands. What is out of view is left out.</param>
    internal static void Draw(Span<byte> pixels, int width, PartBox marked)
    {
        var height = pixels.Length / (width * PixelBytes);
        var line = Math.Max(MinLine, (width + Unit - 1) / Unit);
        var edge = (line + 1) / 2;
        var around = line + edge;
        var (left, right) = Side(marked.Left, marked.Width, width, around);
        var (top, bottom) = Side(marked.Top, marked.Height, height, around);
        Ring(pixels, width, (left, top, right, bottom), edge, [255, 255, 255, 255]);
        Ring(pixels, width, (left + edge, top + edge, right - edge, bottom - edge), line, [48, 40, 220, 255]);
    }

    // from the first pixel to the one after the last, with room for the lines, inside the picture
    private static (int From, int To) Side(double start, double length, int most, int around) =>
        (Math.Clamp((int)Math.Floor(start * most) - around, 0, most), Math.Clamp((int)Math.Ceiling((start + length) * most) + around, 0, most));

    private static void Ring(Span<byte> pixels, int width, (int Left, int Top, int Right, int Bottom) box, int thick, ReadOnlySpan<byte> colour)
    {
        for (var y = box.Top; y < box.Bottom; y++)
        {
            var whole = y < box.Top + thick || y >= box.Bottom - thick;
            for (var x = box.Left; x < box.Right; x++)
            {
                if (whole || x < box.Left + thick || x >= box.Right - thick)
                {
                    colour.CopyTo(pixels.Slice(((y * width) + x) * PixelBytes, PixelBytes));
                }
            }
        }
    }
}
