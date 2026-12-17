using Aw.Kernel;

namespace Aw.Meta.Core.Worktrees;

/// <summary>The one tree a --path scope names, in its own file to keep the inspector under the file-length limit.</summary>
public sealed partial class WorktreeInspector
{
    // SweptAt: when the last --path sweep of that tree started.
    private sealed record NamedTree(WorktreeEntry? Tree, DateTimeOffset? SweptAt);

    // The marker is kept under the path git lists, so every spelling of the tree finds it, and no other tree does.
    private async ValueTask<Result<NamedTree>> Named(IReadOnlyList<WorktreeEntry> entries, WorktreeScope scope, CancellationToken cancellationToken)
    {
        var found = scope.Path is { } path ? PhysicalPath.Find(files, entries, path) : Results.Success<WorktreeEntry?>(value: null);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } tree)
        {
            return new NamedTree(Tree: null, SweptAt: null);
        }

        var since = await values.Get(KvKeys.WorktreesPathSweepStart(WorktreeRoots.Normalize(tree.Path)), cancellationToken).ConfigureAwait(false);
        return since.IsError ? since.Error : new NamedTree(tree, Parse(since.Value));
    }
}
