using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Views.Workshop;

/// <summary>Draws the picture of a page in an image.</summary>
internal static class PictureFile
{
    /// <summary>Puts a picture in an image, and lets go of the one before.</summary>
    /// <param name="image">The image.</param>
    /// <param name="picture">The picture, or null for none.</param>
    /// <returns>False when the file is no picture.</returns>
    internal static bool Draw(Image image, PagePicture? picture)
    {
        var before = image.Source as Bitmap;
        image.Source = picture is null ? null : Read(picture.Png);
        before?.Dispose();
        return picture is null || image.Source is not null;
    }

    private static Bitmap? Read(ReadOnlyMemory<byte> png)
    {
        using var file = new MemoryStream(png.ToArray());
        try
        {
            return new Bitmap(file);
        }
        catch (ArgumentException)
        {
            return null;   // why: a file that is no picture is not drawn, and then it is not sent
        }
    }
}
