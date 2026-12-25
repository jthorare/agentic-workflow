using System.Text.Json;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Infrastructure.Locks;

/// <summary><see cref="ISlotWaits"/> over the files 'heavy' writes in its locks folder.</summary>
/// <param name="locks">The locks folder.</param>
/// <param name="processes">Says whether a wait file's writer still runs.</param>
internal sealed class SlotWaitFiles(string locks, IProcessProbe processes) : ISlotWaits
{
    // 'since' has whole seconds, and a start time is derived from the boot time.
    private static readonly TimeSpan _startTolerance = TimeSpan.FromSeconds(5);

    public TimeSpan Waited(string worktree, DateTimeOffset since, DateTimeOffset now) =>
        SlotWaits.Waited(Finished(), Waiting(), worktree, since, now);

    public DateTimeOffset? WaitingSince(string worktree) => SlotWaits.WaitingSince(Waiting(), worktree);

    private string[] Finished() => Text(Path.Combine(locks, "heavy-waited.log"))?.Split('\n') ?? [];

    // One JSON file per job that waits now; a job that took its slot while we looked, or a file being written, is skipped.
    private List<(DateTimeOffset Since, string Folder)> Waiting()
    {
        List<(DateTimeOffset, string)> waiting = [];
        var folder = Path.Combine(locks, "heavy-wait");
        foreach (var file in Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : [])
        {
            // 'heavy' removes its file on the way out, but not after SIGKILL: only a live writer's file counts. A pid that a later
            // process took started after the wait did.
            if (Read(Text(file)) is { } job && processes.Facts(job.Pid) is { Running: true } writer && !(writer.StartedAt > job.Since + _startTolerance))
            {
                waiting.Add((job.Since, job.Folder));
            }
        }

        return waiting;
    }

    private static (DateTimeOffset Since, string Folder, int Pid)? Read(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? string.Empty);
            return document.RootElement is { ValueKind: JsonValueKind.Object } job
                && job.TryGetProperty("since", out var since) && since.TryGetDateTimeOffset(out var from)
                && job.TryGetProperty("cwd", out var cwd) && cwd.GetString() is { } where
                && job.TryGetProperty("pid", out var pid) && pid.TryGetInt32(out var writer)
                    ? (from, where, writer)
                    : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Text(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
