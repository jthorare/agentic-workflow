using Aw.Evidence.Core.Geometry;
using Aw.Evidence.Core.Images;

namespace Aw.Evidence.Core.Ios;

/// <summary>A text as it was drawn, read from the picture: the colour behind it, its strongest contrast and whether its last row of pixels still holds ink.</summary>
/// <param name="Contrast">The WCAG contrast of the drawn pixel that stands out most from the background, 1 to 21.</param>
/// <param name="TouchesBottom">Whether letters reach the last row: a line that fits leaves room under its letters, so these are cut.</param>
internal sealed record TextInk(double Contrast, bool TouchesBottom)
{
    // A pixel this far from the background is part of a letter and not its soft edge.
    private const double InkContrast = 2;

    private static readonly double[] _linear = [.. Enumerable.Range(0, 256).Select(static c => Linear(c / 255d))];   // per pixel, a power is slow

    internal static TextInk Read(RgbaImage image, Region area)
    {
        var background = Luminance(MostCommon(image, area));
        var strongest = 1d;
        for (var y = area.Y; y < area.Bottom; y++)
        {
            for (var x = area.X; x < area.Right; x++)
            {
                strongest = Math.Max(strongest, Ratio(background, Luminance(image.PixelAt(x, y))));
            }
        }

        return new TextInk(strongest, HasLetterIn(image, area, background));
    }

    // Ink that comes in from the side of the last row is no letter: it is the round end of a badge, or a line under the text.
    private static bool HasLetterIn(RgbaImage image, Region area, double background)
    {
        var inLetter = false;
        for (var x = area.X + 1; x < area.Right; x++)
        {
            var was = IsInk(x - 1);
            var now = IsInk(x);
            if (inLetter && was && !now)
            {
                return true;
            }

            inLetter = (inLetter || !was) && now;
        }

        return false;

        bool IsInk(int x) => Ratio(background, Luminance(image.PixelAt(x, area.Bottom - 1))) >= InkContrast;
    }

    private static uint MostCommon(RgbaImage image, Region area)
    {
        Dictionary<uint, int> counts = [];
        for (var y = area.Y; y < area.Bottom; y++)
        {
            for (var x = area.X; x < area.Right; x++)
            {
                var pixel = image.PixelAt(x, y);
                counts[pixel] = counts.GetValueOrDefault(pixel) + 1;
            }
        }

        return counts.MaxBy(static c => c.Value).Key;
    }

    private static double Ratio(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    private static double Luminance(uint rgba) =>
        (0.2126 * _linear[rgba >> 24]) + (0.7152 * _linear[(rgba >> 16) & 0xFF]) + (0.0722 * _linear[(rgba >> 8) & 0xFF]);

    private static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
}
