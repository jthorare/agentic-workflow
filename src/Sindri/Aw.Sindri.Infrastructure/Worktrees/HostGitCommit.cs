using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The host's commit for a session (<see cref="IHostGitCommit"/>). It commits only in the worktree the launch record names, and only when that path is its own real path (no symlink along it)
/// and git's top level. git runs with no system or global config (GIT_CONFIG_NOSYSTEM=1, GIT_CONFIG_GLOBAL=/dev/null), no hooks, no fsmonitor, no ssh, no signing, and every clean, smudge and
/// process filter the repo's config names emptied, so nothing the worktree brings runs on the host. The names come from each config file git reads for the repo: '.git/config', the files it includes and '.git/config.worktree'; when they can't be read, the commit is refused. A file with a 'filter' attribute that names a driver is refused (SND-WT-001), since no filter runs. The message goes on stdin ('-F -') and the paths after '--'; it never amends.
/// </summary>
/// <param name="identity">The author and committer; null reads the owner's global 'user.name' and 'user.email' once (the commit itself runs with no global config), else 'Sindri &lt;sindri@localhost&gt;'.</param>
internal sealed class HostGitCommit((string Name, string Email)? identity = null) : IHostGitCommit
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(60);

    // No system or global config, and none of git's own variables that would point it at another repo, index, helper or config.
    private static readonly Dictionary<string, string?> _environment = new(StringComparer.Ordinal)
    {
        ["GIT_CONFIG_NOSYSTEM"] = "1",
        ["GIT_CONFIG_GLOBAL"] = "/dev/null",
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["LC_ALL"] = "C",
        ["GIT_DIR"] = null,
        ["GIT_WORK_TREE"] = null,
        ["GIT_INDEX_FILE"] = null,
        ["GIT_EXEC_PATH"] = null,
        ["GIT_SSH_COMMAND"] = null,
        ["GIT_EXTERNAL_DIFF"] = null,
        ["GIT_CONFIG"] = null,   // only 'git config' reads it, so the filter names would come from another file than the commit uses
        ["GIT_CONFIG_COUNT"] = null,
        ["GIT_CONFIG_PARAMETERS"] = null,
    };

    private static readonly string[] _guard =
    [
        "-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=", "-c", "core.sshCommand=false", "-c", "commit.gpgsign=false", "-c", "gpg.program=false", "-c", "core.editor=false",
    ];

    public async ValueTask<Result<string>> Commit(HostGitCommitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Validate() is { } invalid)
        {
            return invalid;
        }

        var worktree = request.Worktree.TrimEnd('/');
        if (await Verify(worktree, request.Paths, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var (name, email) = await Identity(cancellationToken).ConfigureAwait(false);
        var filters = await Run(worktree, ["config", "--name-only", "--get-regexp", "^filter\\."], input: null, [], cancellationToken).ConfigureAwait(false);
        string[] guard = [.. _guard, "-c", "user.name=" + name, "-c", "user.email=" + email, .. FilterGuard(filters.Output)];
        if ((Unguarded(worktree, filters) ?? await Filtered(worktree, request.Paths, guard, cancellationToken).ConfigureAwait(false)) is { } filtered)
        {
            return filtered;
        }

        var added = await Run(worktree, ["add", "--all", "--", .. request.Paths], input: null, guard, cancellationToken).ConfigureAwait(false);
        if (added.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"git add failed in {worktree}: {Reason(added)}");
        }

        var committed = await Run(worktree, ["commit", "--no-verify", "--no-edit", "-F", "-", "--", .. request.Paths], request.Message, guard, cancellationToken).ConfigureAwait(false);
        if (committed.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"git commit failed in {worktree}: {Reason(committed)}");
        }

        var head = await Run(worktree, ["rev-parse", "--verify", "HEAD^{commit}"], input: null, guard, cancellationToken).ConfigureAwait(false);
        return head.Exit == 0 && head.Output.Length == 40 ? head.Output : SindriErrors.WorktreeGitFailed.With($"the new commit in {worktree} can't be read: {Reason(head)}");
    }

    // Why the filters can't all be emptied: the read failed (exit 1 is "no filter"), or a name that '-c' can't carry: git ends the key at the first '=', and an argument is always UTF-8.
    private static Error? Unguarded(string worktree, GitRun filters) =>
        filters.Exit is not (0 or 1) ? SindriErrors.WorktreeGitFailed.With($"git config failed in {worktree}: {Reason(filters)}")
        : filters.Output.Contains('=', StringComparison.Ordinal) || filters.Output.Contains('\uFFFD', StringComparison.Ordinal) ? SindriErrors.WorktreeInvalid.With($"the git config of {worktree} has a filter driver whose name has '=' or is not UTF-8, so the host can't turn it off; rename the driver")
        : null;

    private (string Name, string Email)? _owner = identity;

    // The owner's identity, read with git's normal config (a read runs nothing); the commit runs without that config, so it is passed back as '-c' values.
    private async ValueTask<(string Name, string Email)> Identity(CancellationToken cancellationToken)
    {
        if (_owner is { } known)
        {
            return known;
        }

        var name = await GitProcess.Run("/", ["config", "--global", "--get", "user.name"], cancellationToken).ConfigureAwait(false);
        var email = await GitProcess.Run("/", ["config", "--global", "--get", "user.email"], cancellationToken).ConfigureAwait(false);
        _owner = (name.Exit == 0 && name.Output.Length > 0 ? name.Output : "Sindri", email.Exit == 0 && email.Output.Length > 0 ? email.Output : "sindri@localhost");
        return _owner.Value;
    }

    /// <summary>Why the commit is refused: the worktree is reached through a symlink, is not git's top level, or a path goes through a symlink. Null when it may go on.</summary>
    private static async Task<Error?> Verify(string worktree, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(worktree) || !string.Equals(RealPath.Of(worktree), worktree, StringComparison.Ordinal))
        {
            return SindriErrors.WorktreeInvalid.With($"{worktree} is not a folder reached without a symlink");
        }

        var top = await Run(worktree, ["rev-parse", "--show-toplevel"], input: null, _guard, cancellationToken).ConfigureAwait(false);
        if (top.Exit != 0 || !string.Equals(top.Output, worktree, StringComparison.Ordinal))
        {
            return SindriErrors.WorktreeInvalid.With($"{worktree} is not the top level of a git worktree");
        }

        return paths.FirstOrDefault(p => ThroughLink(worktree, p)) is { } linked
            ? SindriErrors.WorktreeInvalid.With($"'{linked}' goes through a symlink; name the files inside the worktree itself")
            : null;
    }

    // Each folder between the worktree and the file must be a real folder: a link would let a commit read outside the worktree.
    private static bool ThroughLink(string worktree, string path)
    {
        var current = worktree;
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts[..^1])
        {
            current = current + "/" + part;
            if (new DirectoryInfo(current) is { Exists: true, LinkTarget: not null } || new FileInfo(current).LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Why the commit is refused: a file it would commit has a 'filter' attribute that names a driver (Git LFS, git-crypt). The host runs no filter, so the commit would store the raw file where
    /// every other commit of the repo holds the filtered form. The files are the changed and new ones under <paramref name="paths"/> and the ones already staged there, since 'git commit -- paths'
    /// takes a staged blob as it is. Null when none has such a filter; a file git lists as deleted stores nothing and a symlink is never filtered, so both pass. The names travel as bytes
    /// (<see cref="Run"/> with '-z'), so one with a leading space or one that is not UTF-8 reaches 'git check-attr' as git wrote it.
    /// </summary>
    private static async Task<Error?> Filtered(string worktree, IReadOnlyList<string> paths, IReadOnlyList<string> guard, CancellationToken cancellationToken)
    {
        var files = await Run(worktree, ["ls-files", "-z", "--modified", "--others", "--exclude-standard", "--", .. paths], input: null, guard, cancellationToken).ConfigureAwait(false);
        if (files.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"git ls-files failed in {worktree}: {Reason(files)}");
        }

        // The index against HEAD: a file staged raw and unchanged since is not '--modified', yet the commit takes it. A staged removal stores nothing ('d' leaves it out).
        var staged = await Run(worktree, ["diff", "--cached", "--name-only", "--no-renames", "--no-ext-diff", "--diff-filter=d", "-z", "--", .. paths], input: null, guard, cancellationToken).ConfigureAwait(false);
        if (staged.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"git diff --cached failed in {worktree}: {Reason(staged)}");
        }

        var names = files.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Concat(staged.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            return null;
        }

        var deleted = await Run(worktree, ["ls-files", "-z", "--deleted", "--", .. paths], input: null, guard, cancellationToken).ConfigureAwait(false);
        if (deleted.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"git ls-files failed in {worktree}: {Reason(deleted)}");
        }

        var attributes = await Run(worktree, ["check-attr", "-z", "--stdin", "filter"], string.Concat(names.Select(static n => n + "\0")), guard, cancellationToken).ConfigureAwait(false);
        if (attributes.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"git check-attr failed in {worktree}: {Reason(attributes)}");
        }

        var gone = deleted.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        return FilteredPaths(attributes.Output).FirstOrDefault(f => !gone.Contains(f.Path) && !IsLink(worktree, f.Path)) is { Path: not null } hit
            ? SindriErrors.WorktreeInvalid.With($"'{Text(hit.Path)}' has the git attribute filter={Text(hit.Filter)}; the host commit runs no filter, so it would store the raw file. Leave it out, or commit it with a git that runs the '{Text(hit.Filter)}' filter")
            : null;
    }

    // git stores a symlink's target and never filters it. A name that is not UTF-8 can't be looked up here, so it counts as a file and stays refused.
    private static bool IsLink(string worktree, string raw)
    {
        var text = Text(raw);
        return !text.Contains('\uFFFD', StringComparison.Ordinal) && new FileInfo(worktree + "/" + text).LinkTarget is not null;
    }

    /// <summary>
    /// The paths of 'git check-attr -z filter' output (path, attribute and value, each ended by NUL) whose filter attribute names a driver. 'unspecified', 'unset' and 'set' (a bare 'filter')
    /// name none, and git runs no filter for them. '' ('filter=') counts: git runs a driver of the empty name ('[filter ""]') for it.
    /// </summary>
    internal static IEnumerable<(string Path, string Filter)> FilteredPaths(string attributes)
    {
        var fields = attributes.Split('\0');
        for (var i = 0; i + 2 < fields.Length; i += 3)
        {
            if (fields[i + 2] is not ("unspecified" or "unset" or "set"))
            {
                yield return (fields[i], fields[i + 2]);
            }
        }
    }

    /// <summary>
    /// '-c filter.&lt;name&gt;.clean=' and the rest for every filter driver the repo's config names, so none of its commands runs (an empty command is no filter). The empty name counts:
    /// '[filter ""]' lists as 'filter..clean' and is emptied as '-c filter..clean='.
    /// </summary>
    internal static IEnumerable<string> FilterGuard(string names)
    {
        var drivers = names.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static n => n.StartsWith("filter.", StringComparison.Ordinal) && n.LastIndexOf('.') is var dot and >= 7 ? n[7..dot] : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);
        foreach (var driver in drivers)
        {
            foreach (var key in new[] { "clean=", "smudge=", "process=", "required=false" })
            {
                yield return "-c";
                yield return $"filter.{driver}.{key}";
            }
        }
    }

    // A name read with 'raw' holds one char per byte; this is the text to show for it.
    private static string Text(string raw) => Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(raw));

    /// <summary>Runs git. A call with '-z' is raw: its input and output are bytes (Latin-1, one char each) and the output is not trimmed, since NUL-separated file names need not be UTF-8.</summary>
    private static async Task<GitRun> Run(string worktree, string[] args, string? input, IReadOnlyList<string> guard, CancellationToken cancellationToken)
    {
        var raw = args.Contains("-z", StringComparer.Ordinal);
        var start = ChildEnvironment.Start("git", ["-C", worktree, .. guard, .. args], _environment);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.RedirectStandardInput = true;
        if (raw)
        {
            start.StandardOutputEncoding = Encoding.Latin1;
            start.StandardInputEncoding = Encoding.Latin1;
        }

        Process? git;
        try
        {
            git = Process.Start(start);
        }
        catch (Win32Exception e) // boundary: no git on PATH is an expected failure the caller reports
        {
            return new GitRun(-1, string.Empty, $"git can't run: {e.Message}");
        }

        using (git)
        {
            return git is null ? new GitRun(-1, string.Empty, "git didn't start") : await Answer(git, input, raw, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<GitRun> Answer(Process git, string? input, bool raw, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_budget);
        try
        {
            // The reads start first: git answers while it still reads (check-attr echoes each name), and a full output pipe would stop both sides.
            var output = git.StandardOutput.ReadToEndAsync(deadline.Token);
            var error = git.StandardError.ReadToEndAsync(deadline.Token);
            try
            {
                if (input is not null)
                {
                    await git.StandardInput.WriteAsync(input.AsMemory(), deadline.Token).ConfigureAwait(false);
                }

                git.StandardInput.Close();
            }
            catch (IOException) // boundary: git ended before it read all of its input; its exit code and stderr say why
            {
            }

            await git.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            var text = await output.ConfigureAwait(false);
            return new GitRun(git.ExitCode, raw ? text : text.Trim(), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            git.Kill();
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new GitRun(-1, string.Empty, "git didn't answer within 60 s");
        }
    }

    private static string Reason(GitRun run) => run.Error.Trim().Length > 0 ? run.Error.Trim() : "exit " + run.Exit.ToString(CultureInfo.InvariantCulture);
}
