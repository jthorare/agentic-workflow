using System.Globalization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>This computer's own counters at one moment; each is null when it can't be read.</summary>
/// <param name="FreeMemory">The available memory in bytes.</param>
/// <param name="SwappedOut">The bytes written to swap since the computer started.</param>
/// <param name="Load">The one-minute load average.</param>
internal sealed record HostCounters(long? FreeMemory, long? SwappedOut, double? Load)
{
    /// <summary>macOS: 'vm_stat' and 'sysctl -n vm.loadavg' ("{ 20.04 24.34 30.81 }").</summary>
    public static HostCounters FromMac(string? vmStat, string? loadAverage) => new(
        vmStat is null ? null : Launch.FreeMemory.FromVmStat(vmStat),
        vmStat is null ? null : Launch.FreeMemory.Number(vmStat, "Swapouts:") * Launch.FreeMemory.Number(vmStat, "page size of "),
        First(loadAverage?.TrimStart('{', ' ')));

    /// <summary>Linux: /proc/meminfo, /proc/vmstat and /proc/loadavg.</summary>
    public static HostCounters FromLinux(string? memInfo, string? vmStat, string? loadAverage) => new(
        memInfo is null ? null : Launch.FreeMemory.FromMemInfo(memInfo),
        vmStat is null ? null : Launch.FreeMemory.Number(vmStat, "pswpout ") * Environment.SystemPageSize,
        First(loadAverage));

    /// <summary>This computer's counters now.</summary>
    public static async ValueTask<HostCounters> Read(CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsMacOS())
        {
            var pages = ViewerProcess.Output("vm_stat", [], cancellationToken).AsTask();
            var load = ViewerProcess.Output("/usr/sbin/sysctl", ["-n", "vm.loadavg"], cancellationToken).AsTask();
            return FromMac(await pages.ConfigureAwait(false), await load.ConfigureAwait(false));
        }

        return FromLinux(
            await Text("/proc/meminfo", cancellationToken).ConfigureAwait(false),
            await Text("/proc/vmstat", cancellationToken).ConfigureAwait(false),
            await Text("/proc/loadavg", cancellationToken).ConfigureAwait(false));
    }

    private static async ValueTask<string?> Text(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // why: sysctl writes a decimal comma in some languages
    private static double? First(string? text) =>
        double.TryParse(text?.Split(' ', 2)[0].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
}
