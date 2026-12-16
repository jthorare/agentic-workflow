using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Testing;

/// <summary>
/// A branch diff in memory: named refs over whole trees. History is linear, so the merge base of a base and a head is the base;
/// the added lines are the head lines outside the longest common subsequence of the two texts' lines, as git's diff finds them for small edits.
/// </summary>
public sealed class FakeRepoDiff : IRepoDiff
{
    private readonly Dictionary<string, string> _checkouts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CommitSha> _refs = new(StringComparer.Ordinal);
    private readonly Dictionary<CommitSha, IReadOnlyDictionary<string, string>> _trees = [];

    /// <summary>Makes a path a checkout (or a worktree) of a main checkout.</summary>
    /// <param name="path">The checkout or worktree.</param>
    /// <param name="main">Its main checkout.</param>
    /// <returns>This fake.</returns>
    public FakeRepoDiff WithCheckout(string path, string main)
    {
        _checkouts[path] = main;
        return this;
    }

    /// <summary>Records a commit's whole tree and points a ref at it ('HEAD', 'refs/heads/main', any name).</summary>
    /// <param name="reference">The ref.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="files">Every file of the commit with its text.</param>
    /// <returns>This fake.</returns>
    public FakeRepoDiff WithCommit(string reference, CommitSha commit, IReadOnlyDictionary<string, string> files)
    {
        _trees[commit] = files;
        _refs[reference] = commit;
        return this;
    }

    /// <inheritdoc />
    public ValueTask<Result<string>> MainCheckout(string path, CancellationToken cancellationToken)
        => ValueTask.FromResult<Result<string>>(_checkouts.TryGetValue(path, out var main) ? main : CodeIndexErrors.RepoNotFound.With("the path is not in a git repo"));

    /// <inheritdoc />
    public ValueTask<Result<RepoChanges>> Changes(string path, string? baseRef, string? headRef, CancellationToken cancellationToken)
    {
        if (new[] { baseRef, headRef }.Any(r => r is not null && (r.Length == 0 || r.StartsWith('-') || r.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))))
        {
            return Done<RepoChanges>(CodeIndexErrors.QueryInvalid.With("a ref is empty, starts with '-', or holds a space or a control character"));
        }

        var head = Resolve(headRef ?? "HEAD");
        var tip = baseRef is null ? DefaultBranchRefs.InOrder.Select(Resolve).FirstOrDefault(r => r is not null) : Resolve(baseRef);
        if (head is not { } h || tip is not { } b)
        {
            return Done<RepoChanges>(CodeIndexErrors.RepoNotFound.With("a ref is not a commit in the repo"));
        }

        var files = _trees[b].Keys.Union(_trees[h].Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(p => Changed(p, _trees[b].GetValueOrDefault(p), _trees[h].GetValueOrDefault(p)))
            .OfType<ChangedFile>()
            .ToList();
        return Done<RepoChanges>(new RepoChanges(b, h, files));
    }

    /// <inheritdoc />
    public ValueTask<Result<string?>> Text(string path, CommitSha commit, string file, CancellationToken cancellationToken)
        => Done(Results.Success(_trees.TryGetValue(commit, out var tree) && tree.TryGetValue(file, out var text) && text.Length <= CodeIndexRules.MaxDiffFileBytes ? text : null));

    private CommitSha? Resolve(string reference)
        => _refs.TryGetValue(reference, out var commit) ? commit
            : CommitSha.TryFrom(reference, out var sha) && _trees.ContainsKey(sha) ? sha
            : null;

    private static ChangedFile? Changed(string path, string? before, string? after)
        => after is null ? new ChangedFile(path, Deleted: true, [])
            : string.Equals(before, after, StringComparison.Ordinal) ? null
            : new ChangedFile(path, Deleted: false, Added(Lines(before ?? string.Empty), Lines(after)));

    private static string[] Lines(string text) => text.Length == 0 ? [] : text.TrimEnd('\n').Split('\n');

    /// <summary>The 1-based head lines outside a longest common subsequence of the two line lists.</summary>
    private static List<int> Added(string[] before, string[] after)
    {
        var table = new int[before.Length + 1, after.Length + 1];
        for (var i = before.Length - 1; i >= 0; i--)
        {
            for (var j = after.Length - 1; j >= 0; j--)
            {
                table[i, j] = string.Equals(before[i], after[j], StringComparison.Ordinal) ? table[i + 1, j + 1] + 1 : Math.Max(table[i + 1, j], table[i, j + 1]);
            }
        }

        var added = new List<int>();
        var (x, y) = (0, 0);
        while (y < after.Length)
        {
            if (x < before.Length && string.Equals(before[x], after[y], StringComparison.Ordinal))
            {
                (x, y) = (x + 1, y + 1);
            }
            else if (x < before.Length && table[x + 1, y] >= table[x, y + 1])
            {
                x++;
            }
            else
            {
                added.Add(++y);
            }
        }

        return added;
    }

    private static ValueTask<Result<T>> Done<T>(Result<T> result) => ValueTask.FromResult(result);
}
