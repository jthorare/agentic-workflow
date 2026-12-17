using System.Security.Cryptography;
using System.Text;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.Health;

/// <summary>
/// Compares the installed C# binaries and aw-meta itself with origin/main in the toolkit checkout (issue #4249). A binary is stale when
/// a file of its inputs changed between the commit it was built at and origin/main (git diff over the pathspecs install-cs.sh recorded),
/// so a box stops running a binary from before a fix without anyone noticing. A binary whose state can't be told is unknown, never
/// current. Nothing is rebuilt or reinstalled: the line names the fix. Each binary keeps one row, health.binary-drift.&lt;name&gt; =
/// &lt;fingerprint&gt;=&lt;verdict&gt;, where the fingerprint hashes its revision, the origin/main commit and its pathspecs: a repeated health run
/// on the same origin/main runs no git diff, and a moved origin/main overwrites the row instead of adding one (#4578). Once one git call
/// times out, the run makes no more git calls: each binary not judged yet reads unknown, so a slow disk can't hold health for a timeout
/// per binary.
/// </summary>
/// <param name="runner">Runs git.</param>
/// <param name="binaries">What the installed build was made from.</param>
/// <param name="build">aw-meta's own stamp.</param>
/// <param name="values">Keeps each verdict.</param>
/// <param name="paths">Names the toolkit checkout.</param>
internal sealed class BinaryStaleCheck(ICommandRunner runner, IInstalledBinaries binaries, IBuildInfo build, IKeyValueStore values, MetaPaths paths)
{
    private const string Self = "aw-meta";

    private const string Dirty = "-dirty";

    private const string MetaPathsUnreadable = "origin/main has no readable scripts/meta-build-paths.txt";

    private const string KeyPrefix = "health.binary-drift.";

    private const string TimedOutDetail = "git timed out, so it wasn't compared";

    // With no toolkit checkout there is no origin/main to compare with, so no binary can be judged (unknown is never current).
    private const string NoToolkit = "unknown: every installed binary (no toolkit checkout to compare with). Fix: set AW_TOOLKIT or link ~/.agentic-workflow/toolkit";

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

    private enum State
    {
        Current,
        Stale,
        Unknown,
    }

    private sealed record Verdict(string Name, State State, string Detail);

    // Set by the first git call of this run that times out; every later git call is skipped. Warning resets it.
    private bool _gitTimedOut;

    /// <summary>The line naming each stale or unknown binary.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The line, or null when every binary is current.</returns>
    internal async ValueTask<string?> Warning(CancellationToken cancellationToken)
    {
        if (paths.Toolkit is not { Length: > 0 } toolkit)
        {
            return NoToolkit;
        }

        _gitTimedOut = false;
        var read = await binaries.Read(cancellationToken).ConfigureAwait(false);
        var installed = read.IsSuccess ? read.Value : [];
        var selfCommit = build.Read().Commit;
        var main = await Line(["git", "-C", toolkit, "rev-parse", "--verify", "-q", "origin/main^{commit}"], cancellationToken).ConfigureAwait(false);
        if (main is null)
        {
            var all = new[] { Self }.Concat(installed.Select(static b => b.Name)).Order(StringComparer.Ordinal).ToList();
            return _gitTimedOut
                ? Render([.. all.Select(static n => new Verdict(n, State.Unknown, TimedOutDetail))], read.IsError, toolkit)
                : $"unknown: {string.Join(", ", all)} (the toolkit checkout {toolkit} has no origin/main). Fix: git -C {toolkit} fetch origin";
        }

        var selfPaths = await MetaBuildPaths(toolkit, cancellationToken).ConfigureAwait(false);
        var verdicts = new List<Verdict>();
        foreach (var binary in installed.Prepend(new InstalledBinary(Self, selfCommit, selfPaths)))
        {
            verdicts.Add(Unjudgeable(binary, _gitTimedOut) ?? await Judge(toolkit, main, binary, cancellationToken).ConfigureAwait(false));
        }

        return Render(verdicts, read.IsError, toolkit);
    }

    // A binary whose build can't be compared at all: no commit, uncommitted changes, or no recorded inputs. Null when git can compare it.
    // aw-meta's inputs come from origin/main's scripts/meta-build-paths.txt, not from an install record: null paths mean git couldn't
    // read that file (or timed out reading it), and an empty list means it names no pathspec.
    private static Verdict? Unjudgeable(InstalledBinary binary, bool timedOut) => binary switch
    {
        { Unreadable: true } => new Verdict(binary.Name, State.Unknown, "its build record can't be read"),
        { Revision: "" or "unknown" } => new Verdict(binary.Name, State.Unknown, "not stamped with a commit"),
        _ when binary.Revision.EndsWith(Dirty, StringComparison.Ordinal) => new Verdict(binary.Name, State.Unknown, $"built from uncommitted changes at {binary.Revision[..^Dirty.Length]}"),
        { Name: Self, Paths: null } when timedOut => new Verdict(binary.Name, State.Unknown, TimedOutDetail),
        { Name: Self, Paths: null } => new Verdict(binary.Name, State.Unknown, MetaPathsUnreadable),
        { Name: Self, Paths.Count: 0 } => new Verdict(binary.Name, State.Unknown, "origin/main's scripts/meta-build-paths.txt lists no input paths"),
        { Paths: not { Count: > 0 } } => new Verdict(binary.Name, State.Unknown, "no input paths recorded: installed before #4249"),
        _ => null,
    };

    private async ValueTask<Verdict> Judge(string toolkit, string main, InstalledBinary binary, CancellationToken cancellationToken)
    {
        var (name, revision, inputs) = (binary.Name, binary.Revision, binary.Paths ?? []);
        var (key, fingerprint) = (KeyPrefix + name, Fingerprint(revision, main, inputs));
        var kept = await values.Get(key, cancellationToken).ConfigureAwait(false);
        if (kept.IsSuccess && Cached(kept.Value, fingerprint) is { } state)
        {
            return new Verdict(name, state, $"built at {revision}");
        }

        var run = await Git(["git", "-C", toolkit, "diff", "--quiet", $"{revision}...{main}", "--", .. inputs], cancellationToken).ConfigureAwait(false);
        State? judged = run?.ExitCode switch { 0 => State.Current, 1 => State.Stale, _ => null };
        if (judged is not { } verdict)
        {
            return new Verdict(name, State.Unknown, _gitTimedOut ? TimedOutDetail : $"git can't compare {revision} with origin/main");
        }

        _ = await values.Set(key, $"{fingerprint}={verdict}", cancellationToken).ConfigureAwait(false);
        return new Verdict(name, verdict, $"built at {revision}");
    }

    // The kept verdict when the row's fingerprint is this one; null for no row, another fingerprint, or a value it can't parse.
    private static State? Cached(string? kept, string fingerprint)
    {
        if (kept is null)
        {
            return null;
        }

        var at = kept.IndexOf('=', StringComparison.Ordinal);
        if (at <= 0 || !kept.AsSpan(0, at).SequenceEqual(fingerprint))
        {
            return null;
        }

        return Enum.TryParse<State>(kept.AsSpan(at + 1), out var state) && state is State.Current or State.Stale ? state : null;
    }

    // aw-meta's inputs: origin/main's scripts/meta-build-paths.txt, one pathspec per line, '#' comments and blank lines left out.
    private async ValueTask<IReadOnlyList<string>?> MetaBuildPaths(string toolkit, CancellationToken cancellationToken)
    {
        var run = await Git(["git", "-C", toolkit, "show", "origin/main:scripts/meta-build-paths.txt"], cancellationToken).ConfigureAwait(false);
        if (run is not { ExitCode: 0 })
        {
            return null;
        }

        return [.. run.Stdout.Split('\n').Select(static l => l.Trim()).Where(static l => l.Length > 0 && !l.StartsWith('#'))];
    }

    private static string? Render(List<Verdict> verdicts, bool unreadable, string toolkit)
    {
        var stale = verdicts.Where(static v => v.State == State.Stale).ToList();
        var unknown = verdicts.Where(static v => v.State == State.Unknown).ToList();
        if (stale.Count == 0 && unknown.Count == 0 && !unreadable)
        {
            return null;
        }

        var parts = new List<string>();
        if (stale.Count > 0)
        {
            parts.Add("stale: " + string.Join(", ", stale.Select(static v => $"{v.Name} ({v.Detail})")) + ", origin/main changed their inputs");
        }

        if (unknown.Count > 0)
        {
            parts.Add("unknown: " + string.Join(", ", unknown.Select(static v => $"{v.Name} ({v.Detail})")));
        }

        if (unreadable)
        {
            parts.Add("unknown: the installed build's record can't be read");
        }

        return string.Join("; ", parts) + ". Fix: " + string.Join(", then ", Fixes([.. stale, .. unknown], unreadable, toolkit));
    }

    private static List<string> Fixes(List<Verdict> needs, bool unreadable, string toolkit)
    {
        // A binary git timed out on was never compared: reinstalling it may change nothing, so its fix is another health run.
        var compared = needs.FindAll(static v => !string.Equals(v.Detail, TimedOutDetail, StringComparison.Ordinal));
        var fixes = new List<string>();
        if (unreadable || compared.Exists(static v => !string.Equals(v.Name, Self, StringComparison.Ordinal)))
        {
            fixes.Add("scripts/install-cs.sh");
        }

        if (compared.Exists(static v => string.Equals(v.Name, Self, StringComparison.Ordinal)))
        {
            fixes.Add("scripts/install-meta.sh");
        }

        if (compared.Count < needs.Count)
        {
            fixes.Add("aw-meta health again");
        }

        if (compared.Exists(static v => v.Detail.StartsWith("git can't compare", StringComparison.Ordinal) || string.Equals(v.Detail, MetaPathsUnreadable, StringComparison.Ordinal)))
        {
            fixes.Insert(0, $"git -C {toolkit} fetch origin");
        }

        return fixes;
    }

    // Runs git with the 10 s timeout, unless an earlier call of this run timed out (the cap on the run's wall time). Null for a skipped
    // call, a timeout (which sets the cap), a run that failed to start or output over WholeOutput's cap (its start is missing, so it must
    // not be parsed, as in RepoCommands); otherwise the result, whatever its exit code.
    private async ValueTask<CommandResult?> Git(string[] argv, CancellationToken cancellationToken)
    {
        if (_gitTimedOut)
        {
            return null;
        }

        var run = await runner.Run(WholeOutput.Request(argv, _timeout), cancellationToken).ConfigureAwait(false);
        if (run.IsSuccess && run.Value.TimedOut)
        {
            _gitTimedOut = true;
        }

        return run.IsSuccess && !run.Value.TimedOut && !WholeOutput.IsCut(run.Value) ? run.Value : null;
    }

    private static string Fingerprint(string revision, string main, IReadOnlyList<string> inputs)
    {
        var text = string.Join('\n', [revision, main, .. inputs]);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    // The first line of stdout when git exits 0 in time; null for anything else.
    private async ValueTask<string?> Line(string[] argv, CancellationToken cancellationToken)
    {
        var run = await Git(argv, cancellationToken).ConfigureAwait(false);
        if (run is not { ExitCode: 0 })
        {
            return null;
        }

        var text = run.Stdout.Trim();
        return text.Length == 0 ? null : text;
    }
}
