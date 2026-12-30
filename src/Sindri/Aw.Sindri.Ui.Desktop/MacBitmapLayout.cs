using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>Describes the geometry and pixel encoding of a captured macOS AppKit bitmap.</summary>
/// <param name="Width">Pixel width.</param>
/// <param name="Height">Pixel height.</param>
/// <param name="BytesPerRow">Row stride in bytes.</param>
/// <param name="SamplesPerPixel">Samples per pixel (must be 4).</param>
/// <param name="BitsPerPixel">Bits per pixel (must be 32).</param>
/// <param name="BitmapFormat">NSBitmapFormat flags.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct MacBitmapLayout(int Width, int Height, int BytesPerRow, int SamplesPerPixel, int BitsPerPixel, nuint BitmapFormat);
