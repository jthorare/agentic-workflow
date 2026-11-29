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
/// current. Nothing is rebuilt or reinstalled: the line names the fix. Each current or stale verdict is kept per revision, origin/main
/// commit and pathspecs, so a repeated health run on the same origin/main runs no git diff.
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

    /// <summary>The line naming each stale or unknown binary.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The line, or null when every binary is current.</returns>
    internal async ValueTask<string?> Warning(CancellationToken cancellationToken)
    {
        if (paths.Toolkit is not { Length: > 0 } toolkit)
        {
            return NoToolkit;
        }

        var read = await binaries.Read(cancellationToken).ConfigureAwait(false);
        var installed = read.IsSuccess ? read.Value : [];
        var selfCommit = build.Read().Commit;
        var main = await Line(["git", "-C", toolkit, "rev-parse", "--verify", "-q", "origin/main^{commit}"], cancellationToken).ConfigureAwait(false);
        if (main is null)
        {
            var names = string.Join(", ", new[] { Self }.Concat(installed.Select(static b => b.Name)).Order(StringComparer.Ordinal));
            return $"unknown: {names} (the toolkit checkout {toolkit} has no origin/main). Fix: git -C {toolkit} fetch origin";
        }

        var selfPaths = await MetaBuildPaths(toolkit, cancellationToken).ConfigureAwait(false);
        var verdicts = new List<Verdict>();
        foreach (var binary in installed.Prepend(new InstalledBinary(Self, selfCommit, selfPaths)))
        {
            verdicts.Add(Unjudgeable(binary) ?? await Judge(toolkit, main, binary, cancellationToken).ConfigureAwait(false));
        }

        return Render(verdicts, read.IsError, toolkit);
    }

    // A binary whose build can't be compared at all: no commit, uncommitted changes, or no recorded inputs. Null when git can compare it.
    // aw-meta's inputs come from origin/main's scripts/meta-build-paths.txt, not from an install record: null paths mean git couldn't
    // read that file, and an empty list means it names no pathspec.
    private static Verdict? Unjudgeable(InstalledBinary binary) => binary switch
    {
        { Unreadable: true } => new Verdict(binary.Name, State.Unknown, "its build record can't be read"),
        { Revision: "" or "unknown" } => new Verdict(binary.Name, State.Unknown, "not stamped with a commit"),
        _ when binary.Revision.EndsWith(Dirty, StringComparison.Ordinal) => new Verdict(binary.Name, State.Unknown, $"built from uncommitted changes at {binary.Revision[..^Dirty.Length]}"),
        { Name: Self, Paths: null } => new Verdict(binary.Name, State.Unknown, MetaPathsUnreadable),
        { Name: Self, Paths.Count: 0 } => new Verdict(binary.Name, State.Unknown, "origin/main's scripts/meta-build-paths.txt lists no input paths"),
        { Paths: not { Count: > 0 } } => new Verdict(binary.Name, State.Unknown, "no input paths recorded: installed before #4249"),
        _ => null,
    };

    private async ValueTask<Verdict> Judge(string toolkit, string main, InstalledBinary binary, CancellationToken cancellationToken)
    {
        var (name, revision, inputs) = (binary.Name, binary.Revision, binary.Paths ?? []);
        var key = KeyPrefix + Fingerprint(revision, main, inputs);
        var kept = await values.Get(key, cancellationToken).ConfigureAwait(false);
        if (kept.IsSuccess && kept.Value is { } known && Enum.TryParse<State>(known, out var state) && state is State.Current or State.Stale)
        {
            return new Verdict(name, state, $"built at {revision}");
        }

        var run = await runner.Run(new CommandRequest(["git", "-C", toolkit, "diff", "--quiet", $"{revision}...{main}", "--", .. inputs], _timeout), cancellationToken).ConfigureAwait(false);
        State? judged = run.IsSuccess && !run.Value.TimedOut ? run.Value.ExitCode switch { 0 => State.Current, 1 => State.Stale, _ => null } : null;
        if (judged is not { } verdict)
        {
            return new Verdict(name, State.Unknown, $"git can't compare {revision} with origin/main");
        }

        _ = await values.Set(key, verdict.ToString(), cancellationToken).ConfigureAwait(false);
        return new Verdict(name, verdict, $"built at {revision}");
    }

    // aw-meta's inputs: origin/main's scripts/meta-build-paths.txt, one pathspec per line, '#' comments and blank lines left out.
    private async ValueTask<IReadOnlyList<string>?> MetaBuildPaths(string toolkit, CancellationToken cancellationToken)
    {
        var run = await runner.Run(new CommandRequest(["git", "-C", toolkit, "show", "origin/main:scripts/meta-build-paths.txt"], _timeout), cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess || run.Value.TimedOut || run.Value.ExitCode != 0)
        {
            return null;
        }

        return [.. run.Value.Stdout.Split('\n').Select(static l => l.Trim()).Where(static l => l.Length > 0 && !l.StartsWith('#'))];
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
        var fixes = new List<string>();
        if (unreadable || needs.Exists(static v => !string.Equals(v.Name, Self, StringComparison.Ordinal)))
        {
            fixes.Add("scripts/install-cs.sh");
        }

        if (needs.Exists(static v => string.Equals(v.Name, Self, StringComparison.Ordinal)))
        {
            fixes.Add("scripts/install-meta.sh");
        }

        if (needs.Exists(static v => v.Detail.StartsWith("git can't compare", StringComparison.Ordinal) || string.Equals(v.Detail, MetaPathsUnreadable, StringComparison.Ordinal)))
        {
            fixes.Insert(0, $"git -C {toolkit} fetch origin");
        }

        return fixes;
    }

    private static string Fingerprint(string revision, string main, IReadOnlyList<string> inputs)
    {
        var text = string.Join('\n', [revision, main, .. inputs]);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    // The first line of stdout when git exits 0 in time; null for anything else.
    private async ValueTask<string?> Line(string[] argv, CancellationToken cancellationToken)
    {
        var run = await runner.Run(new CommandRequest(argv, _timeout), cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess || run.Value.TimedOut || run.Value.ExitCode != 0)
        {
            return null;
        }

        var text = run.Value.Stdout.Trim();
        return text.Length == 0 ? null : text;
    }
}
