using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Pure pixel-buffer unpacking and channel conversion for macOS AppKit NSBitmapImageRep captures (issue 7048, row 126).
/// Unpacks strided RGBA8, ARGB8, or 32-bit little-endian buffers into tightly packed BGRA8 pixels for <see cref="PagePicture.Of"/>.
/// </summary>
internal static class MacBitmapPixels
{
    internal const int PixelBytes = 4;
    internal const int MaxDimension = 16_384;
    internal const nuint AlphaFirstFlag = 1u;                  // NSBitmapFormatAlphaFirst
    internal const nuint FloatingPointFlag = 1u << 2;          // NSBitmapFormatFloatingPointSamples
    internal const nuint SixteenBitMask = (1u << 8) | (1u << 10);
    internal const nuint ThirtyTwoBitLittleEndianFlag = 1u << 9; // NSBitmapFormatThirtyTwoBitLittleEndian

    /// <summary>Unpacks a strided 32-bit 8-bpc non-planar bitmap buffer into tightly packed BGRA8 bytes, or null when invalid.</summary>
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
        var littleEndian32 = (layout.BitmapFormat & ThirtyTwoBitLittleEndianFlag) != 0;
        for (var y = 0; y < layout.Height; y++)
        {
            ConvertRow(raw.Slice(y * layout.BytesPerRow, rowBytes), output.AsSpan(y * rowBytes, rowBytes), alphaFirst, littleEndian32);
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

    private static bool IsValidLayout(int rawLength, MacBitmapLayout layout) =>
        HasSupportedFormat(layout) && HasValidBounds(rawLength, layout);

    private static bool HasSupportedFormat(MacBitmapLayout layout) =>
        !layout.IsPlanar
        && layout.BitsPerSample == 8
        && layout.SamplesPerPixel == PixelBytes
        && layout.BitsPerPixel == 32
        && (layout.BitmapFormat & (FloatingPointFlag | SixteenBitMask)) == 0;

    private static bool HasValidBounds(int rawLength, MacBitmapLayout layout)
    {
        if (layout.Width is <= 0 or > MaxDimension || layout.Height is <= 0 or > MaxDimension)
        {
            return false;
        }

        var rowBytes = (long)layout.Width * PixelBytes;
        var required = ((long)(layout.Height - 1) * layout.BytesPerRow) + rowBytes;
        return layout.BytesPerRow >= rowBytes && rawLength >= required && (long)layout.Width * layout.Height * PixelBytes <= int.MaxValue;
    }

    private static void ConvertRow(ReadOnlySpan<byte> src, Span<byte> dst, bool alphaFirst, bool littleEndian32)
    {
        if (littleEndian32 && alphaFirst)
        {
            // 32-bit LE ARGB in memory is already [B, G, R, A]
            src.CopyTo(dst);
            return;
        }

        for (var i = 0; i < src.Length; i += PixelBytes)
        {
            if (littleEndian32)
            {
                // 32-bit LE RGBA in memory is [A, B, G, R] -> [B, G, R, A]
                (dst[i], dst[i + 1], dst[i + 2], dst[i + 3]) = (src[i + 1], src[i + 2], src[i + 3], src[i]);
            }
            else if (alphaFirst)
            {
                // ARGB -> BGRA
                (dst[i], dst[i + 1], dst[i + 2], dst[i + 3]) = (src[i + 3], src[i + 2], src[i + 1], src[i]);
            }
            else
            {
                // RGBA -> BGRA
                (dst[i], dst[i + 1], dst[i + 2], dst[i + 3]) = (src[i + 2], src[i + 1], src[i], src[i + 3]);
            }
        }
    }
}
