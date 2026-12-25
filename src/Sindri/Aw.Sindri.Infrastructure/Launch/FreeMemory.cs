using System.Globalization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The memory a new process can get without swapping, in bytes; null when it can't be read, and then nothing is held.</summary>
internal static class FreeMemory
{
    private static readonly string[] _macPages = ["Pages free:", "Pages inactive:", "Pages purgeable:"];

    /// <summary>Linux: 'MemAvailable' of /proc/meminfo (not 'MemFree', which leaves out the cache the kernel gives back).</summary>
    public static long? FromMemInfo(string meminfo) => Number(meminfo, "MemAvailable:") * 1024;

    /// <summary>macOS: the free, inactive and purgeable pages of 'vm_stat', times its page size.</summary>
    public static long? FromVmStat(string vmStat)
    {
        var size = vmStat.IndexOf("page size of ", StringComparison.Ordinal);
        var page = size < 0 ? null : Digits(vmStat.AsSpan(size + "page size of ".Length));
        var pages = _macPages.Select(name => Number(vmStat, name)).ToArray();
        return page is null || pages.Any(static p => p is null) ? null : pages.Sum(static p => p.GetValueOrDefault()) * page;
    }

    /// <summary>This computer's available memory.</summary>
    public static async ValueTask<long?> Read(CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsMacOS())
        {
            return await ViewerProcess.Output("vm_stat", [], cancellationToken).ConfigureAwait(false) is { } pages ? FromVmStat(pages) : null;
        }

        try
        {
            return FromMemInfo(await File.ReadAllTextAsync("/proc/meminfo", cancellationToken).ConfigureAwait(false));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static long? Number(string text, string name)
    {
        var at = text.IndexOf(name, StringComparison.Ordinal);
        return at < 0 ? null : Digits(text.AsSpan(at + name.Length));
    }

    private static long? Digits(ReadOnlySpan<char> text)
    {
        text = text.TrimStart();
        var end = text.IndexOfAnyExceptInRange('0', '9');
        return long.TryParse(end < 0 ? text : text[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
