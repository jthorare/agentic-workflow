using System.Globalization;
using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Model;
using Aw.BugFix.Core.Ports;
using Aw.Kernel;

namespace Aw.BugFix.Infrastructure;

/// <summary>The git CLI on PATH.</summary>
internal sealed class GitProcess : IGit
{
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(2);
    private static readonly string[] _mainRefs = ["origin/HEAD", "origin/main", "main"];

    public Result<string> Head(string directory) => Value(directory, "rev-parse", "HEAD");

    public Result<string> Branch(string directory) => Value(directory, "rev-parse", "--abbrev-ref", "HEAD");

    public Result<bool> IsClean(string directory) =>
        Value(directory, "status", "--porcelain", "--untracked-files=no").Map(static s => s.Length == 0);

    // From the root, so the whole work tree counts (ls-files lists only below the directory it runs in).
    public Result<IReadOnlyList<string>> Untracked(string directory) =>
        Root(directory).Bind(root => Paths(root, "ls-files", "--others", "--exclude-standard", "-z"));

    public Result<string> Root(string directory) => Value(directory, "rev-parse", "--show-toplevel");

    public Result<string> RelativeDirectory(string directory) =>
        Value(directory, "rev-parse", "--show-prefix").Map(static p => p.TrimEnd('/'));

    public Result<bool> IsCommittedUnchanged(string root, string file)
    {
        var committed = Run(root, "rev-parse", "--verify", "--quiet", $"HEAD:{file}");
        if (committed.ExitCode != 0)
        {
            return false;
        }

        return Value(root, "hash-object", "--", file).Map(working => working == committed.Output.Trim());
    }

    public Result<bool> IsAncestor(string directory, string ancestor, string commit)
    {
        var run = Run(directory, "merge-base", "--is-ancestor", ancestor, commit);
        return run.ExitCode switch
        {
            0 => true,
            1 => false,
            _ => Failed(run, "merge-base"),
        };
    }

    public Result<bool> SameTree(string directory, string first, string second) =>
        Value(directory, "rev-parse", $"{first}^{{tree}}").Bind(a => Value(directory, "rev-parse", $"{second}^{{tree}}").Map(b => a == b));

    // The baseline merged with the main commit the candidate merged: the replay of that merge onto the baseline, so
    // the diff from it holds only the fix. Any trouble (no main ref, a conflict, an old git) falls back to the baseline.
    public string NetBase(string directory, string baseline, string candidate)
    {
        if (MainCommitOf(directory, candidate) is not { } mainCommit)
        {
            return baseline;
        }

        var merged = Run(directory, "merge-tree", "--write-tree", baseline, mainCommit);
        return merged.ExitCode == 0 && merged.Output.Split('\n')[0].Trim() is { Length: > 0 } tree ? tree : baseline;
    }

    // Main's commits the baseline lacks, up to the one the candidate's branch last met: what NetBase adds to the baseline.
    public Result<IReadOnlyList<MainCommit>> MainCommits(string directory, string baseline, string candidate)
    {
        if (MainCommitOf(directory, candidate) is not { } mainCommit)
        {
            return Results.Success<IReadOnlyList<MainCommit>>([]);
        }

        var run = Run(directory, "log", "--no-merges", "--reverse", "--format=%H%x1f%P%x1f%B%x1e", $"{baseline}..{mainCommit}");
        return run.ExitCode == 0
            ? Results.Success<IReadOnlyList<MainCommit>>([.. run.Output.Split('\u001e', StringSplitOptions.RemoveEmptyEntries).Select(static r => r.Trim('\n').Split('\u001f')).Where(static f => f.Length == 3 && f[1].Length > 0)
                .Select(static f => new MainCommit(f[0], f[1], f[2]))])
            : Failed(run, "log");
    }

    // What the branch holds past where it left its parent branch: the red commit's own change (the check and its wiring), also
    // when the red sits on a branch stacked on another PR branch. Empty when the baseline is on main or main can't be found.
    public Result<CommitDiff> BranchChange(string directory, string baseline, string? redBase)
    {
        if (MainRefOf(directory) is not { } main || MergeBaseWith(directory, baseline, main) is not { } mergeBase)
        {
            return new CommitDiff(string.Empty, string.Empty);
        }

        return Value(directory, "rev-parse", baseline).Bind(sha =>
            string.Equals(sha, mergeBase, StringComparison.Ordinal)
                ? new CommitDiff(string.Empty, string.Empty)
                : Diff(directory, RedBase(directory, sha, main, mergeBase), baseline));
    }

    // The tree-ish the red's change is measured from. The parent branch is the nearest ref whose tip is a proper ancestor of the
    // baseline, ignoring refs main already holds (a merged old branch) and refs named like a branch that holds the baseline (an earlier
    // pushed state of the red's own branch). The tree is that tip plus what main added to the red by a merge, so a main merge
    // before the baseline stays out. No such ref, or any git failure: the merge base with main.
    private static string RedBase(string directory, string baseline, string main, string mergeBase)
    {
        if (NearestTip(directory, baseline, ParentTips(directory, baseline, main)) is not { } tip)
        {
            return mergeBase;
        }

        var merged = Run(directory, "merge-tree", "--write-tree", tip, mergeBase);
        return merged.ExitCode == 0 && merged.Output.Split('\n')[0].Trim() is { Length: > 0 } tree ? tree : tip;
    }

    // The tips that can be the red's parent branch; none on a git failure.
    private static List<string> ParentTips(string directory, string baseline, string main)
    {
        // One process for every ref: tips reachable from the baseline and not from main.
        var below = Refs(directory, $"--merged={baseline}", $"--no-merged={main}");
        // The red's own branch names: every ref that holds the baseline (the branch usually has fix commits past it by judge time).
        if (below is not { Count: > 0 } || Refs(directory, $"--contains={baseline}") is not { } holding)
        {
            return [];
        }

        var own = holding.Select(static r => r.Name).ToHashSet(StringComparer.Ordinal);
        return [.. below.Where(r => !string.Equals(r.Sha, baseline, StringComparison.Ordinal) && !own.Contains(r.Name)).Select(static r => r.Sha).Distinct(StringComparer.Ordinal)];
    }

    // The tip no other tip sits above. Usually one; of several, the one with the fewest commits up to the baseline.
    private static string? NearestTip(string directory, string baseline, List<string> tips)
    {
        if (tips.Count <= 1)
        {
            return tips.FirstOrDefault();
        }

        var independent = Run(directory, ["merge-base", "--independent", .. tips]);
        return independent.ExitCode == 0
            ? independent.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static l => l.Trim()).MinBy(tip => CommitsBetween(directory, tip, baseline))
            : null;
    }

    private static int CommitsBetween(string directory, string from, string to) =>
        Run(directory, "rev-list", "--count", $"{from}..{to}") is { ExitCode: 0 } count && int.TryParse(count.Output.Trim(), CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;

    // Branches and remote branches that pass the filters, without a remote's HEAD; null on a git failure.
    private static List<(string Sha, string Name)>? Refs(string directory, params string[] filters)
    {
        var listed = Run(directory, ["for-each-ref", .. filters, "--format=%(objectname) %(refname)", "refs/heads", "refs/remotes"]);
        return listed.ExitCode != 0
            ? null
            : [.. listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(static l => l.TrimEnd('\r').Split(' ', 2))
                .Where(static f => f.Length == 2 && !f[1].EndsWith("/HEAD", StringComparison.Ordinal))
                .Select(static f => (f[0], BranchName(f[1])))];
    }

    // refs/heads/a/b -> a/b; refs/remotes/origin/a/b -> a/b (a remote's name has no '/').
    private static string BranchName(string refName)
    {
        const string heads = "refs/heads/";
        const string remotes = "refs/remotes/";
        if (refName.StartsWith(heads, StringComparison.Ordinal))
        {
            return refName[heads.Length..];
        }

        var rest = refName.StartsWith(remotes, StringComparison.Ordinal) ? refName[remotes.Length..] : refName;
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? rest : rest[(slash + 1)..];
    }

    public Result<string> CommitOf(string directory, string revision) => throw new NotSupportedException();

    public Result<string> MergeBase(string directory, string first, string second) => throw new NotSupportedException();

    public Result<string> FileAt(string directory, string commit, string path)
    {
        var run = Run(directory, "show", $"{commit}:{path}");
        return run.ExitCode == 0 ? run.Output : Failed(run, "show");
    }

    public Result<IReadOnlyList<string>> FilesDeclaring(string directory, string commit, string under, string typeName)
    {
        if (!typeName.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            return Results.Success<IReadOnlyList<string>>([]);   // not a type name: nothing to look for, and nothing to put in a pattern
        }

        var pattern = $"(^|[^[:alnum:]_])(class|record|struct|interface)[[:space:]]+{typeName}([^[:alnum:]_]|$)";
        // --full-name and :(top) keep the pathspec and the printed paths repository-relative when directory is a subdirectory.
        var run = Run(directory, "grep", "-l", "--full-name", "-E", pattern, commit, "--", $":(top){under}");
        if (run.ExitCode == 1)
        {
            return Results.Success<IReadOnlyList<string>>([]);   // git grep exits 1 when nothing matches
        }

        var prefix = commit + ":";
        return run.ExitCode == 0
            ? Results.Success<IReadOnlyList<string>>([.. run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).Select(l => l.StartsWith(prefix, StringComparison.Ordinal) ? l[prefix.Length..] : l).Order(StringComparer.Ordinal)])
            : Failed(run, "grep");
    }

    // The commit of main the candidate's branch last met, or null when main can't be found.
    private static string? MainCommitOf(string directory, string candidate) =>
        MainRefOf(directory) is { } main ? MergeBaseWith(directory, candidate, main) : null;

    // The first of origin/HEAD, origin/main and main that exists, or null.
    private static string? MainRefOf(string directory) =>
        _mainRefs.FirstOrDefault(main => Run(directory, "rev-parse", "--verify", "--quiet", $"{main}^{{commit}}").ExitCode == 0);

    private static string? MergeBaseWith(string directory, string commit, string main)
    {
        var mergeBase = Run(directory, "merge-base", commit, main);
        return mergeBase.ExitCode == 0 && mergeBase.Output.Trim() is { Length: > 0 } mainCommit ? mainCommit : null;
    }

    // -z: raw (unquoted) paths; --no-renames: a moved test reports its old path too.
    public Result<IReadOnlyList<string>> ChangedFiles(string directory, string from, string to) =>
        Paths(directory, "diff", "--name-only", "--no-renames", "-z", from, to);

    public Result<IReadOnlyList<string>> AddedFiles(string directory, string from, string to) =>
        Paths(directory, "diff", "--name-only", "--no-renames", "--diff-filter=A", "-z", from, to);

    // Lock files and build output are noise to judge; without the full diff judge still has the stat.
    public Result<CommitDiff> Diff(string directory, string from, string to) =>
        Value(directory, "diff", "--stat", from, to).Map(stat =>
        {
            var full = Run(directory, "diff", from, to, "--", ".", ":(glob,exclude)**/package-lock.json", ":(glob,exclude)**/*.lock", ":(glob,exclude)**/pnpm-lock.yaml", ":(glob,exclude)**/packages.lock.json", ":(glob,exclude)**/dist/**");
            return new CommitDiff(stat, full.ExitCode == 0 ? full.Output : null);
        });

    private static Result<IReadOnlyList<string>> Paths(string directory, params string[] args)
    {
        var run = Run(directory, args);
        return run.ExitCode == 0
            ? Results.Success<IReadOnlyList<string>>(run.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            : Failed(run, args[0]);
    }

    private static Result<string> Value(string directory, params string[] args)
    {
        var run = Run(directory, args);
        return run.ExitCode == 0 ? run.Output.TrimEnd('\n') : Failed(run, args[0]);
    }

    private static ProcessResult Run(string directory, params string[] args)
    {
        var start = Processes.Start("git", ["-C", directory, "-c", "core.quotepath=off", .. args]);
        CheckEnvironment.StripGit(start.Environment);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        return Processes.Capture(start, _timeout);
    }

    private static Error Failed(ProcessResult run, string command)
    {
        var reason = run.Error.Trim().Split('\n')[0];
        return BugFixErrors.GitFailed.With($"git {command} failed: {(reason.Length > 0 ? reason : string.Create(CultureInfo.InvariantCulture, $"exit {run.ExitCode}"))}");
    }
}
