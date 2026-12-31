using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Aw.Hooks.Infrastructure;

internal static partial class SafeRegularFile
{
    [LibraryImport("libc", EntryPoint = "flock")]
    private static partial int Flock(int fd, int operation);

    internal static IDisposable? Lock(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            try { return IsSymlink(path) ? null : File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return null; }
        }
        var fd = PosixOpen(path, ReadOnlyNoFollowFlags() | (OperatingSystem.IsMacOS() ? 0x1000000 : 0x80000));
        if (fd < 0)
        {
            return null;
        }

        if ((Directory.Exists(path) || PosixLseek(fd, 0, SeekCur) >= 0) && Flock(fd, 2 | 4) == 0)
        {
            return new SafeFileHandle(fd, ownsHandle: true);
        }

        _ = PosixClose(fd);
        return null;
    }

    internal static (string Text, long Length, string? Earlier)? ReadTranscript(
        string path, long minimumLength = 0, bool fallback = true, bool usage = false)
    {
        const int TailBytes = 1_048_576;
        try
        {
            using var handle = OpenRead(path);
            if (handle == null)
            {
                return null;
            }

            using var stream = new FileStream(handle, FileAccess.Read);
            var length = stream.Length;
            if (length < minimumLength)
            {
                return null;
            }

            // Include one preceding byte to distinguish a record boundary from a clipped first line.
            var buffer = new byte[Math.Min(length, TailBytes + 1)];
            var offset = length - buffer.Length;
            stream.Position = offset;
            stream.ReadExactly(buffer);
            var first = length <= TailBytes ? 0 : FirstCompleteLine(buffer);
            var tail = Encoding.UTF8.GetString(buffer.AsSpan(first));
            var earlier = fallback && first > 0 ? EarlierRecord(stream, buffer, length, offset + first, usage) : null;
            return (tail, length, earlier);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static int FirstCompleteLine(byte[] buffer)
    {
        var newline = Array.IndexOf(buffer, (byte)'\n');
        return newline < 0 ? buffer.Length : newline + 1;
    }

    // Walk complete records newest first. Keep byte offsets across windows, so a long row can be
    // recovered without splitting UTF-8 or expanding the tail used for screenshot collection.
    private static string? EarlierRecord(FileStream stream, byte[] buffer, long length, long tailStart, bool usage)
    {
        var end = length;
        var offset = length - buffer.Length;
        var count = buffer.Length;
        while (true)
        {
            var cursor = count;
            while (cursor > 0)
            {
                var newline = buffer.AsSpan(0, cursor).LastIndexOf((byte)'\n');
                if (newline < 0 && offset > 0)
                {
                    break;
                }

                var start = offset + newline + 1;
                var row = RecordBytes(stream, buffer.AsMemory(newline + 1, count - newline - 1), start, end);
                if (MatchesRecord(row, usage))
                {
                    return start < tailStart ? Encoding.UTF8.GetString(row.Span) : null;
                }

                end = start - 1;
                cursor = newline;
            }

            if (offset == 0)
            {
                return null;
            }

            count = (int)Math.Min(offset, buffer.Length);
            offset -= count;
            stream.Position = offset;
            stream.ReadExactly(buffer.AsSpan(0, count));
        }
    }

    private static ReadOnlyMemory<byte> RecordBytes(FileStream stream, Memory<byte> available, long start, long end)
    {
        var size = end - start;
        if (size <= available.Length)
        {
            return available[..(int)size];
        }

        if (size > 16 * 1024 * 1024)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        var row = new byte[size];
        stream.Position = start;
        stream.ReadExactly(row);
        return row;
    }

    private static bool MatchesRecord(ReadOnlyMemory<byte> row, bool usage)
    {
        if (row.IsEmpty)
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(row, new JsonDocumentOptions { MaxDepth = 128 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            return usage ? HasUsage(root) : root.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String && type.ValueEquals("assistant");
        }
        catch (JsonException) { return false; }
    }

    private static bool HasUsage(JsonElement root)
    {
        if (root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object
            && message.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            return true;
        }

        return root.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object
            && info.TryGetProperty("last_token_usage", out var count) && count.ValueKind == JsonValueKind.Object;
    }

    internal static string? ReadText(string path)
    {
        try
        {
            using var handle = OpenRead(path);
            if (handle == null)
            {
                return null;
            }

            using var stream = new FileStream(handle, FileAccess.Read);
            if (stream.Length > 16 * 1024 * 1024)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static SafeFileHandle? OpenRead(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return IsSymlink(path) ? null : File.OpenHandle(path);
        }

        var fd = PosixOpen(path, ReadOnlyNoFollowFlags());
        if (fd < 0)
        {
            return null;
        }

        if (PosixLseek(fd, 0, SeekCur) >= 0)
        {
            return new SafeFileHandle(fd, ownsHandle: true);
        }
        _ = PosixClose(fd);
        return null;
    }
}
