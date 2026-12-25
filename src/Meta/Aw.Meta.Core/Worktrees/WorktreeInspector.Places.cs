using Aw.Kernel;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Github;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.Worktrees;

// Where each tree can be, and who is there.
public sealed partial class WorktreeInspector
{
    // The repo, its pull requests, each tree's places and who is in them; the first of these that can't be read ends the inspection.
    private async ValueTask<Result<(IReadOnlyList<WorktreeEntry> Entries, List<PrBranch> Pulls, Dictionary<string, Result<List<string>>> Places, IReadOnlyList<ProcessLocation> Scan)>> World(TeamConfig team, bool fetch, string? onlyPath, CancellationToken cancellationToken)
    {
        var directory = team.Repo;
        var fetched = fetch ? await repo.Fetch(directory, pr: null).ConfigureAwait(false) : Results.Ok();
        var main = fetched.IsError ? Results.Failure<string>(fetched.Error) : await repo.Sha(directory, "origin/main").ConfigureAwait(false);
        var listed = main.IsError ? Results.Failure<string>(main.Error) : await repo.WorktreeList(directory).ConfigureAwait(false);
        var pulls = listed.IsError ? Results.Failure<IReadOnlyList<PrBranch>>(listed.Error) : await repo.Branches(directory).ConfigureAwait(false);
        if (pulls.IsError)
        {
            return pulls.Error;
        }

        var entries = PorcelainWorktrees.Parse(listed.Value);
        var places = new Dictionary<string, Result<List<string>>>(StringComparer.Ordinal);
        // only the trees that will be reported: the check before a removal asks about one
        foreach (var entry in entries.Where(e => onlyPath is null || Same(e.Path, onlyPath)))
        {
            places[entry.Path] = await PlacesOf(entry).ConfigureAwait(false);
        }

        var asked = places.Values.Where(p => p.IsSuccess).SelectMany(p => p.Value).Distinct(StringComparer.Ordinal).ToList();
        var scan = await processes.Locations(asked, cancellationToken).ConfigureAwait(false);
        return scan.IsError ? scan.Error : (entries, [.. pulls.Value], places, scan.Value);
    }

    // The directories a tree can go by: as `worktree list` names it, with its links resolved, and as --show-toplevel names it (the
    // disk's spelling, which on macOS can differ in letter case from the listed one). The scan is asked about these and Compose compares
    // with the same list, so neither can use a spelling the other lacks.
    private async ValueTask<Result<List<string>>> PlacesOf(WorktreeEntry entry)
    {
        var toplevel = entry.Prunable ? Results.Success(entry.Path) : await repo.Git(entry.Path, "rev-parse", "--show-toplevel").ConfigureAwait(false);
        if (toplevel.IsError)
        {
            return toplevel.Error;
        }

        var places = new[] { entry.Path, files.Resolve(entry.Path), toplevel.Value }.Select(WorktreeRoots.Normalize).Distinct(StringComparer.Ordinal).ToList();
        return places.TrueForAll(processes.CanTell)
            ? places
            : MetaErrors.HostUnreadable.With("unavailable on macOS: a process can't be matched to a path with a letter outside ASCII or a control character");
    }

    // A process holding a file in the tree, leaving out the OS file browser (#4515).
    private static List<ProcessLocation> OccupantsOf(IReadOnlyList<ProcessLocation> scan, List<string> places) =>
        [.. scan.Where(p => !OsMetadata.IsFileBrowser(p.Command) && places.Exists(place => p.Paths.Any(path => WorktreeRoots.Inside(place, path))))];
}
