using System.Buffers.Binary;
using System.IO.Compression;

namespace Aw.Sindri.Ui.Platform;

/// <summary>Writes pixels as a PNG file: eight bits each of red, green and blue. It needs no picture library, so it runs on any thread and on every system.</summary>
internal static class PngFile
{
    private const int PixelBytes = 4;
    private const int Colours = 3;
    private const int HeaderBytes = 13;
    private const byte Up = 2;   // each line is written as what differs from the one above, which is little on a page

    private static readonly uint[] _crc = CrcTable();

    /// <summary>The file.</summary>
    /// <param name="pixels">Blue, green, red and how solid, with no gap between the lines.</param>
    /// <param name="width">How many pixels a line has.</param>
    /// <returns>The PNG file.</returns>
    internal static byte[] Of(ReadOnlySpan<byte> pixels, int width)
    {
        using var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', (byte)'\r', (byte)'\n', 0x1A, (byte)'\n']);
        Span<byte> header = stackalloc byte[HeaderBytes];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], pixels.Length / (width * PixelBytes));
        (header[8], header[9]) = (8, 2);   // eight bits a colour, red green blue; no other compression, filter or order
        Chunk(file, "IHDR"u8, header);
        Chunk(file, "IDAT"u8, Lines(pixels, width));
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    private static byte[] Lines(ReadOnlySpan<byte> pixels, int width)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            var (now, above, line) = (new byte[width * Colours], new byte[width * Colours], new byte[(width * Colours) + 1]);
            line[0] = Up;
            for (var rest = pixels; !rest.IsEmpty; rest = rest[(width * PixelBytes)..])
            {
                for (var x = 0; x < width; x++)
                {
                    var (from, to) = (x * PixelBytes, x * Colours);
                    (now[to], now[to + 1], now[to + 2]) = (rest[from + 2], rest[from + 1], rest[from]);
                }

                for (var i = 0; i < now.Length; i++)
                {
                    line[i + 1] = unchecked((byte)(now[i] - above[i]));
                }

                zlib.Write(line);
                (now, above) = (above, now);
            }
        }

        return packed.ToArray();
    }

    private static void Chunk(MemoryStream file, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(kind);
        file.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(uint.MaxValue, kind), data));
        file.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var one in data)
        {
            crc = _crc[(byte)(crc ^ one)] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] CrcTable()
    {
        var table = new uint[256];
        for (var i = 0u; i < table.Length; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) == 0 ? value >> 1 : 0xEDB88320 ^ (value >> 1);
            }

            table[i] = value;
        }

        return table;
    }
}
