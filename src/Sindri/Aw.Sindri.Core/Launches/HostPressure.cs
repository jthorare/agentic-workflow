using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Core.Launches;

/// <summary>Whether this computer is too busy for one more agent (#7566).</summary>
public static class HostPressure
{
    private const long Mib = 1024 * 1024;
    private const long Gib = 1024 * Mib;

    /// <summary>The least free memory a start by Sindri needs: 'workflow.agent.minFreeMemory', 2 GiB without the key, 0 when it is off.</summary>
    /// <param name="profile">The approved profile, or null.</param>
    /// <returns>Bytes.</returns>
    // 2 GiB, low on purpose: a higher number would be a limit on agents
    public static long LeastFreeMemory(SindriProfile? profile)
    {
        var text = profile?.Workflow?.Agent?.MinFreeMemory;
        return string.Equals(text, "0", StringComparison.Ordinal) ? 0 : SandboxUnits.TryParseSize(text, out var bytes) ? bytes : 2 * Gib;
    }

    /// <summary>What a start waits for.</summary>
    /// <param name="load">The computer's load.</param>
    /// <param name="profile">The approved profile, or null.</param>
    /// <returns>The card's sentence, or null when there is room.</returns>
    public static string? Of(HostLoad load, SindriProfile? profile)
    {
        ArgumentNullException.ThrowIfNull(load);
        var limits = profile?.Boards?.HostPressure ?? new BoardHostPressureSettings();
        return Memory(load.FreeMemory, LeastFreeMemory(profile))
            ?? Swap(load.SwapOutPerSecond, limits.MaxSwapOutMiB ?? BoardHostPressureSettings.DefaultMaxSwapOutMiB)
            ?? Cpu(load.LoadPercent, limits.MaxLoadPercent ?? BoardHostPressureSettings.DefaultMaxLoadPercent)
            ?? Builds(load.HeavyWaiting, limits.MaxHeavyWaiting ?? BoardHostPressureSettings.DefaultMaxHeavyWaiting);
    }

    private static string? Memory(long? free, long least) =>
        free < least ? Text($"{MemoryWaits.Sentence}{(double)free.Value / Gib:0.#} GB available, {(double)least / Gib:0.#} GB needed") : null;

    private static string? Swap(long? rate, int most) =>
        most > 0 && rate > most * Mib ? Text($"{MemoryWaits.Sentence}the computer swaps {rate.Value / Mib} MB/s, {most} MB/s allowed") : null;

    private static string? Cpu(int? load, int most) =>
        most > 0 && load > most ? Text($"Waits for the CPU: load {load.Value}%, {most}% allowed") : null;

    private static string? Builds(int waiting, int most) =>
        most > 0 && waiting > most ? Text($"Waits for builds: {waiting} wait for a slot, {most} allowed") : null;

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
