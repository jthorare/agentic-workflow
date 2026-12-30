using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Unit tests for <see cref="MacBitmapPixels"/> and <see cref="MacPageReads"/> (issue 7048, row 126).</summary>
[Lane(TestLane.Unit)]
public sealed class MacBitmapPixelsTests
{
    private static readonly PartBox _box = new(0.1, 0.1, 0.3, 0.2);

    [Fact]
    public void Rgba_with_padded_stride_unpacks_to_tight_bgra_and_encodes_png()
    {
        const int width = 20;
        const int height = 10;
        const int bytesPerRow = (width * 4) + 16;   // simulated row alignment padding
        var raw = new byte[bytesPerRow * height];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * bytesPerRow) + (x * 4);
                var even = (x + y) % 2 == 0;
                raw[offset] = even ? (byte)200 : (byte)40;       // R
                raw[offset + 1] = even ? (byte)100 : (byte)180;  // G
                raw[offset + 2] = even ? (byte)50 : (byte)220;   // B
                raw[offset + 3] = 255;                           // A
            }
        }

        var layout = new MacBitmapLayout(width, height, bytesPerRow, SamplesPerPixel: 4, BitsPerPixel: 32, BitmapFormat: 0);
        var bgra = MacBitmapPixels.ToBgra(raw, layout);

        Assert.NotNull(bgra);
        Assert.Equal(width * height * 4, bgra.Length);
        // Pixel (0,0): RGBA(200,100,50,255) -> BGRA(50,100,200,255)
        Assert.Equal([50, 100, 200, 255], bgra[..4]);
        // Pixel (1,0): RGBA(40,180,220,255) -> BGRA(220,180,40,255)
        Assert.Equal([220, 180, 40, 255], bgra[4..8]);

        var picture = MacBitmapPixels.ToPicture(raw, layout, _box);
        Assert.NotNull(picture);
        Assert.False(picture.IsBlank);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], picture.Png.Span[..4].ToArray());
    }

    [Fact]
    public void Argb_alpha_first_flag_swaps_into_bgra()
    {
        byte[] raw = [255, 10, 20, 30, 128, 40, 50, 60];
        var layout = new MacBitmapLayout(Width: 2, Height: 1, BytesPerRow: 8, SamplesPerPixel: 4, BitsPerPixel: 32, MacBitmapPixels.AlphaFirstFlag);

        var bgra = MacBitmapPixels.ToBgra(raw, layout);

        Assert.NotNull(bgra);
        Assert.Equal([30, 20, 10, 255, 60, 50, 40, 128], bgra);
    }

    [Fact]
    public void ThirtyTwoBitLittleEndian_flag_handles_bgra_and_abgr_layouts()
    {
        // LE + AlphaFirst: memory bytes are already [B, G, R, A]
        byte[] leArgb = [50, 100, 200, 255, 220, 180, 40, 128];
        var leArgbLayout = new MacBitmapLayout(2, 1, 8, 4, 32, MacBitmapPixels.ThirtyTwoBitLittleEndianFlag | MacBitmapPixels.AlphaFirstFlag);
        Assert.Equal(leArgb, MacBitmapPixels.ToBgra(leArgb, leArgbLayout));

        // LE without AlphaFirst: memory bytes are [A, B, G, R] -> [B, G, R, A]
        byte[] leRgba = [255, 50, 100, 200, 128, 220, 180, 40];
        var leRgbaLayout = new MacBitmapLayout(2, 1, 8, 4, 32, MacBitmapPixels.ThirtyTwoBitLittleEndianFlag);
        Assert.Equal([50, 100, 200, 255, 220, 180, 40, 128], MacBitmapPixels.ToBgra(leRgba, leRgbaLayout));
    }

    [Fact]
    public void Planar_or_non_8bit_samples_fail_closed_returning_null()
    {
        var raw = new byte[1024];

        Assert.Null(MacBitmapPixels.ToBgra(raw, new MacBitmapLayout(8, 8, 32, 4, 32, 0, BitsPerSample: 8, IsPlanar: true)));
        Assert.Null(MacBitmapPixels.ToBgra(raw, new MacBitmapLayout(8, 8, 32, 4, 32, 0, BitsPerSample: 16, IsPlanar: false)));
    }

    [Fact]
    public void Blank_or_solid_buffers_fail_closed_returning_null_picture()
    {
        var allBlack = new byte[16 * 16 * 4];
        var solidWhite = Enumerable.Repeat((byte)255, 16 * 16 * 4).ToArray();
        var layout = new MacBitmapLayout(16, 16, 64, 4, 32, 0);

        Assert.Null(MacBitmapPixels.ToPicture(allBlack, layout, _box));
        Assert.Null(MacBitmapPixels.ToPicture(solidWhite, layout, _box));
    }

    [Theory]
    [InlineData(0, 10, 40, 4, 32, 0UL)]
    [InlineData(10, 0, 40, 4, 32, 0UL)]
    [InlineData(-1, 10, 40, 4, 32, 0UL)]
    [InlineData(10, 10, 20, 4, 32, 0UL)]   // bytesPerRow smaller than width * 4
    [InlineData(10, 10, 40, 3, 24, 0UL)]   // non-4-channel
    [InlineData(10, 10, 40, 4, 32, 4UL)]   // floating-point samples
    public void Invalid_layouts_fail_closed_returning_null(int width, int height, int bytesPerRow, int samples, int bits, ulong format)
    {
        var raw = new byte[1024];
        var layout = new MacBitmapLayout(width, height, bytesPerRow, samples, bits, (nuint)format);

        Assert.Null(MacBitmapPixels.ToBgra(raw, layout));
    }

    [Fact]
    public void Truncated_buffer_fails_closed_returning_null()
    {
        var raw = new byte[32];
        var layout = new MacBitmapLayout(10, 10, 40, 4, 32, 0);

        Assert.Null(MacBitmapPixels.ToBgra(raw, layout));
    }

    [Fact]
    public async Task Zero_handle_fails_closed_without_crashing()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var reads = new MacPageReads(0);
        var picture = await reads.Picture(_box, TestContext.Current.CancellationToken);

        Assert.Null(picture);
    }
}
