using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Pictures of 100 by 100 pixels.</summary>
internal static class PagePictures
{
    private const int Count = 100 * 100;

    /// <summary>One colour, with some pixels of another.</summary>
    internal static PagePicture Of(byte ground, int others = 0, byte other = 255)
    {
        var pixels = new byte[Count * 4];
        for (var i = 0; i < Count; i++)
        {
            var shade = i < others ? other : ground;
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = (shade, shade, shade, 255);
        }

        return new PagePicture(new byte[] { 1, 2, 3 }, pixels);
    }
}
