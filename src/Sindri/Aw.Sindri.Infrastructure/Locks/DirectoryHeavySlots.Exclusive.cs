using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Locks;

namespace Aw.Sindri.Infrastructure.Locks;

/// <summary>The barrier of a benchmark (specs/tla/HeavyExclusive): one folder beside the slots. While it stands, neither the heavy wrapper nor <see cref="Take"/> starts a job.</summary>
internal sealed partial class DirectoryHeavySlots
{
    /// <summary>The barrier's folder; scripts/heavy.sh knows the same name.</summary>
    internal const string Barrier = "heavy-exclusive.lock";

    private static readonly string[] _pools = ["heavy-light.lock", "heavy-class-"];

    public async ValueTask<Result<HeavySlotTaken>> TakeExclusive(string holder, TimeSpan timeout, IProgress<string>? waiting,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(holder);
        if (settings.Held)
        {
            // why refused and not inherited: the slot that our parent holds would never come free, and a busy computer measures nothing
            return new HeavySlotTaken(Lease: null, "a parent process already holds a heavy slot");
        }

        return await Exclusively(holder, clock.GetUtcNow() + timeout, waiting, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<HeavySlotTaken>> Exclusively(string holder, DateTimeOffset deadline, IProgress<string>? waiting,
        CancellationToken cancellationToken)
    {
        HeavySlotLease? barrier = null;
        try
        {
            while (true)
            {
                if (barrier is null && !MetaWaits())
                {
                    var raised = Raise(holder);
                    if (raised.IsError)
                    {
                        return raised.Error;
                    }

                    barrier = raised.Value;
                }

                if (Busy(barrier) is not { } busy)
                {
                    var taken = new HeavySlotTaken(barrier, string.Empty);
                    barrier = null;
                    return taken;
                }

                waiting?.Report($"waiting until no heavy job runs ({busy})");
                waiting = null;   // said once
                if (!await NextLook(deadline, cancellationToken).ConfigureAwait(false))
                {
                    return new HeavySlotTaken(Lease: null, busy);
                }
            }
        }
        finally
        {
            if (barrier is not null)
            {
                await barrier.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    // why the benchmark can't start yet, or null
    private string? Busy(HeavySlotLease? barrier) =>
        barrier is not null ? (Running() is { Length: > 0 } slots ? HeavySlotHolders.Describe(slots) : null)
        : MetaWaits() ? "a merge gate waits for a slot"
        : "another benchmark is measured: " + HeavySlotHolders.Describe([settings.Barrier]);

    // false when the time is up
    private async ValueTask<bool> NextLook(DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var left = deadline - clock.GetUtcNow();
        if (left <= TimeSpan.Zero)
        {
            return false;
        }

        await Task.Delay(left < _poll ? left : _poll, clock, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private Result<HeavySlotLease?> Raise(string holder)
    {
        var made = TryTake(settings.Barrier);
        return made.IsError ? made.Error
            : !made.Value ? (HeavySlotLease?)null
            : WriteOwner(settings.Barrier, holder) is { } refusal ? SindriErrors.ServiceFailed.With(refusal) : new HeavySlotLease(settings.Barrier);
    }

    private bool Barred() => Directory.Exists(settings.Barrier) && !Reclaim(settings.Barrier);

    // every slot of every shared pool that a job still holds, also one whose wrapper was killed
    private string[] Running()
    {
        if (!Directory.Exists(settings.Folder))
        {
            return [];
        }

        var shared = Directory.EnumerateDirectories(settings.Folder)
            .Where(static d => Array.Exists(_pools, p => Path.GetFileName(d).StartsWith(p, StringComparison.Ordinal)));
        var boxWide = Directory.EnumerateDirectories(Path.GetDirectoryName(settings.Lock) ?? settings.Folder)
            .Where(d => d == settings.Lock || d.StartsWith(settings.Lock + ".", StringComparison.Ordinal));
        return [.. boxWide.Concat(shared).Where(d => IsSlot(d) && IsHeld(d))];
    }

    // 'x.lock' or 'x.lock.<k>'
    private static bool IsSlot(string directory)
    {
        var name = Path.GetFileName(directory);
        var end = name[(name.LastIndexOf('.') + 1)..];
        return end == "lock" || end.All(char.IsAsciiDigit);
    }

    private bool IsHeld(string slot)
    {
        try
        {
            return HolderRecords.JobAlive(slot)
                || (HolderRecords.RecordOf(slot) is { } record ? !(Aged(slot) || HolderRecords.Dead(record))
                    : IsEmpty(slot) ? Age(slot) <= EmptyGrace
                    : !(Aged(slot) || ReclaimLeftovers.AllDead(slot)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Directory.Exists(slot);   // it went away while we looked, or it can't be judged
        }
    }

    // why the reserve without the cap: with one slot the cap leaves none for meta, and meta still asked for it
    private bool MetaWaits() => settings.CurrentReserve(int.MaxValue) > 0 || WaitFiles().Any(IsMeta);

    private IEnumerable<string> WaitFiles()
    {
        var folder = Path.Combine(settings.Folder, "heavy-wait");
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : [];
    }

    private static bool IsMeta(string file)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            return document.RootElement is { ValueKind: JsonValueKind.Object } wait && wait.TryGetProperty("meta", out _)
                && wait.TryGetProperty("pid", out var pid) && pid.TryGetInt32(out var waiter) && HolderRecords.Alive(waiter);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }
}
