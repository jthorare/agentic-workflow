using System.Buffers.Binary;
using System.IO.Compression;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 7048: the picture that is sent has a frame round the marked part, and its file holds the same pixels.</summary>
[Lane(TestLane.Unit)]
public sealed class PictureFrameTests
{
    private const int Wide = 100;

    [Fact]
    public void The_frame_stands_round_the_part_and_leaves_the_part_as_it_is()
    {
        var file = Read(Taken(Wide, new PartBox(0.25, 0.5, 0.5, 0.25)));

        Assert.Equal((Wide, Wide), (file.Width, file.Height));
        Assert.True(IsRed(file, 22, 60) && IsRed(file, 77, 60) && IsRed(file, 50, 47) && IsRed(file, 50, 77));
        Assert.Equal((255, 255, 255), file.At(20, 60));
        Assert.Equal(Page(25, 50), file.At(25, 50));
        Assert.Equal(Page(74, 74), file.At(74, 74));
        Assert.Equal(Page(19, 60), file.At(19, 60));
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(0.9, 0.9, 0.1, 0.1)]
    [InlineData(0, 0.4, 0.2, 0.6)]
    public void A_part_at_the_edge_of_the_view_has_all_four_sides_in_the_picture(double left, double top, double width, double height)
    {
        var file = Read(Taken(Wide, new PartBox(left, top, width, height)));
        var (across, down) = ((int)((left + (width / 2)) * Wide), (int)((top + (height / 2)) * Wide));

        Assert.Contains(Enumerable.Range(0, across), x => IsRed(file, x, down));
        Assert.Contains(Enumerable.Range(across, Wide - across), x => IsRed(file, x, down));
        Assert.Contains(Enumerable.Range(0, down), y => IsRed(file, across, y));
        Assert.Contains(Enumerable.Range(down, Wide - down), y => IsRed(file, across, y));
    }

    [Fact]
    public void A_display_with_twice_the_pixels_gets_a_line_twice_as_wide_at_the_same_place()
    {
        Assert.Equal((4, 8), (Line(1000), Line(2000)));

        static int Line(int width)
        {
            var file = Read(Taken(width, new PartBox(0.25, 0.25, 0.5, 0.5), high: 40));
            return Enumerable.Range((width / 4) - 20, 20).Count(x => IsRed(file, x, 20));
        }
    }

    [Fact]
    public void A_page_that_shows_nothing_gives_no_picture_and_no_frame_hides_it()
    {
        Assert.Null(PagePicture.Of(new byte[Wide * Wide * 4], Wide, new PartBox(0.1, 0.1, 0.8, 0.8)));
        Assert.Null(PagePicture.Of(Pixels(Wide, Wide), 0, default));
        Assert.Null(PagePicture.Of(Pixels(Wide, Wide)[..^4], Wide, default));
    }

    private static PagePicture Taken(int width, PartBox marked, int high = Wide) => PagePicture.Of(Pixels(width, high), width, marked) ?? throw new InvalidOperationException("no picture");

    private static bool IsRed((int Width, int Height, Func<int, int, (int, int, int)> At) file, int x, int y) => file.At(x, y) == (220, 40, 48);

    private static (int Red, int Green, int Blue) Page(int x, int y) => (x % 200, y % 200, 90);

    private static byte[] Pixels(int width, int high)
    {
        var pixels = new byte[width * high * 4];
        for (var i = 0; i < width * high; i++)
        {
            var (red, green, blue) = Page(i % width, i / width);
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = ((byte)blue, (byte)green, (byte)red, 255);
        }

        return pixels;
    }

    // the file as any reader sees it: its header, then each line as what differs from the one above
    private static (int Width, int Height, Func<int, int, (int Red, int Green, int Blue)> At) Read(PagePicture picture)
    {
        var png = picture.Png.Span;
        var (width, height) = (BinaryPrimitives.ReadInt32BigEndian(png[16..]), BinaryPrimitives.ReadInt32BigEndian(png[20..]));
        var length = BinaryPrimitives.ReadInt32BigEndian(png[33..]);
        using var zlib = new ZLibStream(new MemoryStream(png.Slice(41, length).ToArray()), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        var (lines, stride) = (raw.ToArray(), (width * 3) + 1);
        for (var i = stride; i < lines.Length; i++)
        {
            lines[i] = i % stride == 0 ? lines[i] : unchecked((byte)(lines[i] + lines[i - stride]));
        }

        return (width, height, (x, y) => (lines[(y * stride) + (x * 3) + 1], lines[(y * stride) + (x * 3) + 2], lines[(y * stride) + (x * 3) + 3]));
    }
}
