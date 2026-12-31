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

    internal static (string Text, long Length, string? Earlier)? ReadTranscript(string path, long minimumLength = 0, bool fallback = true)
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

            var buffer = new byte[Math.Min(length, TailBytes)];
            var offset = length - buffer.Length;
            var tail = Window(stream, buffer, offset, buffer.Length);
            var earlier = fallback && offset > 0 && !tail.Contains("\"assistant\"", StringComparison.Ordinal)
                ? EarlierAssistant(stream, buffer, offset, tail) : null;
            return (tail, length, earlier);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string Window(FileStream stream, byte[] buffer, long position, int size)
    {
        stream.Position = position;
        var count = stream.ReadAtLeast(buffer.AsSpan(0, size), size, throwOnEndOfStream: false);
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    // Large attachments can push the last assistant line out of the tail. Keep only two windows
    // in memory and return text separately so a fallback never widens the set of screenshots.
    private static string? EarlierAssistant(FileStream stream, byte[] buffer, long offset, string next)
    {
        while (offset > 0)
        {
            var count = (int)Math.Min(offset, buffer.Length);
            offset -= count;
            var chunk = Window(stream, buffer, offset, count);

            var end = next.IndexOf('\n', StringComparison.Ordinal);
            var lines = end >= 0 ? chunk + next[..end] : chunk;
            foreach (var line in lines.Split('\n').Reverse())
            {
                if (IsAssistant(line))
                {
                    return line;
                }
            }

            next = chunk;
        }
        return null;
    }

    private static bool IsAssistant(string line)
    {
        if (!line.Contains("\"assistant\"", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String && type.ValueEquals("assistant");
        }
        catch (JsonException) { return false; }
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
