using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Pure pixel-buffer unpacking and channel conversion for macOS AppKit NSBitmapImageRep captures (issue 7048, row 126).
/// Unpacks strided RGBA8 or ARGB8 buffers into tightly packed BGRA8 pixels for <see cref="PagePicture.Of"/>.
/// </summary>
internal static class MacBitmapPixels
{
    internal const int PixelBytes = 4;
    internal const int MaxDimension = 16_384;
    internal const nuint AlphaFirstFlag = 1;       // NSBitmapFormatAlphaFirst
    internal const nuint FloatingPointFlag = 4;    // NSBitmapFormatFloatingPointSamples

    /// <summary>Unpacks a strided 32-bit RGBA or ARGB buffer into tightly packed BGRA8 bytes, or null when invalid.</summary>
    /// <param name="raw">The raw bitmap buffer.</param>
    /// <param name="layout">The bitmap dimensions, stride, and pixel format.</param>
    /// <returns>Tightly packed BGRA8 pixels, or null when inputs are invalid or unsupported.</returns>
    internal static byte[]? ToBgra(ReadOnlySpan<byte> raw, MacBitmapLayout layout)
    {
        if (!IsValidLayout(raw.Length, layout))
        {
            return null;
        }

        var rowBytes = layout.Width * PixelBytes;
        var output = new byte[rowBytes * layout.Height];
        var alphaFirst = (layout.BitmapFormat & AlphaFirstFlag) != 0;
        for (var y = 0; y < layout.Height; y++)
        {
            ConvertRow(raw.Slice(y * layout.BytesPerRow, rowBytes), output.AsSpan(y * rowBytes, rowBytes), alphaFirst);
        }

        return output;
    }

    /// <summary>Converts a raw AppKit bitmap buffer into a marked <see cref="PagePicture"/>, failing closed with null when invalid or blank.</summary>
    /// <param name="raw">The raw bitmap buffer.</param>
    /// <param name="layout">The bitmap dimensions, stride, and pixel format.</param>
    /// <param name="marked">Where the marked part stands on the page.</param>
    /// <returns>The picture, or null when invalid or blank.</returns>
    internal static PagePicture? ToPicture(ReadOnlySpan<byte> raw, MacBitmapLayout layout, PartBox marked) =>
        ToBgra(raw, layout) is { } bgra ? PagePicture.Of(bgra, layout.Width, marked) : null;

    private static bool IsValidLayout(int rawLength, MacBitmapLayout layout)
    {
        if (layout.Width <= 0 || layout.Height <= 0 || layout.Width > MaxDimension || layout.Height > MaxDimension)
        {
            return false;
        }

        if (layout.SamplesPerPixel != PixelBytes || layout.BitsPerPixel != 32 || (layout.BitmapFormat & FloatingPointFlag) != 0)
        {
            return false;
        }

        var rowBytes = (long)layout.Width * PixelBytes;
        if (layout.BytesPerRow < rowBytes)
        {
            return false;
        }

        var required = ((long)(layout.Height - 1) * layout.BytesPerRow) + rowBytes;
        return rawLength >= required && (long)layout.Width * layout.Height * PixelBytes <= int.MaxValue;
    }

    private static void ConvertRow(ReadOnlySpan<byte> src, Span<byte> dst, bool alphaFirst)
    {
        for (var i = 0; i < src.Length; i += PixelBytes)
        {
            if (alphaFirst)
            {
                // ARGB -> BGRA
                dst[i] = src[i + 3];
                dst[i + 1] = src[i + 2];
                dst[i + 2] = src[i + 1];
                dst[i + 3] = src[i];
            }
            else
            {
                // RGBA -> BGRA
                dst[i] = src[i + 2];
                dst[i + 1] = src[i + 1];
                dst[i + 2] = src[i];
                dst[i + 3] = src[i + 3];
            }
        }
    }
}
