using System.Text.Json;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Locks;

/// <summary><see cref="ISlotWaits"/> over the files 'heavy' writes in its locks folder.</summary>
/// <param name="locks">The locks folder.</param>
internal sealed class SlotWaitFiles(string locks) : ISlotWaits
{
    public TimeSpan Waited(string worktree, DateTimeOffset since, DateTimeOffset now) =>
        SlotWaits.Waited(Finished(), Waiting(), worktree, since, now);

    private string[] Finished() => Text(Path.Combine(locks, "heavy-waited.log"))?.Split('\n') ?? [];

    // One JSON file per job that waits now; a job that took its slot while we looked, or a file being written, is skipped.
    private List<(DateTimeOffset Since, string Folder)> Waiting()
    {
        List<(DateTimeOffset, string)> waiting = [];
        var folder = Path.Combine(locks, "heavy-wait");
        foreach (var file in Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : [])
        {
            if (Read(Text(file)) is { } job)
            {
                waiting.Add(job);
            }
        }

        return waiting;
    }

    private static (DateTimeOffset, string)? Read(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? string.Empty);
            return document.RootElement is { ValueKind: JsonValueKind.Object } job
                && job.TryGetProperty("since", out var since) && since.TryGetDateTimeOffset(out var from)
                && job.TryGetProperty("cwd", out var cwd) && cwd.GetString() is { } where
                    ? (from, where)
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
