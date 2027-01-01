using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

#pragma warning disable MA0182 // why: BoardCardProofSection.axaml uses it, which the analyzer cannot see
namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Draws the bytes of a PNG. Bytes that are no picture draw nothing.</summary>
internal sealed class PngConverter : IValueConverter
{
    /// <summary>Wide enough for the panel on a screen with doubled pixels.</summary>
    private const int Width = 640;

    /// <summary>Gets the one converter.</summary>
    public static PngConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ReadOnlyMemory<byte> { Length: > 0 } png)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(png.ToArray(), writable: false);
            return Bitmap.DecodeToWidth(stream, Width);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
#pragma warning restore MA0182
