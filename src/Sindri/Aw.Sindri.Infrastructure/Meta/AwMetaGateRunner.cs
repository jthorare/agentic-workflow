using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Meta;

/// <summary>
/// The aw-meta gate bridge of 'meta_gate_run' (D12; deps.yaml Sindri to Meta, kind cli). It reads the repo's directory from the live profile, asks
/// 'aw-meta team-list --json' for the team whose config names that directory, then runs 'merge-check', 'gate-run' or 'merge-run' '&lt;pr&gt; --json --team &lt;team&gt;'
/// in the repo's directory, through <see cref="IToolRunner"/>: an argument list, no shell, AW_META_TEAM and AW_META_LANE removed so a lane's variables never pick the team.
/// The program is AW_SINDRI_AW_META when it is an absolute path, else 'aw-meta' looked up on the PATH. aw-meta's exit 0 and 1 both print JSON (1 is a red gate or a refused
/// merge); exit 2 is an error named by its AW-META code only. No aw-meta on the PATH, or no team naming the repo, is 'no team'.
/// </summary>
/// <param name="runner">Runs aw-meta.</param>
/// <param name="profiles">The live profile: the repo's directory.</param>
/// <param name="environment">Reads AW_SINDRI_AW_META.</param>
internal sealed class AwMetaGateRunner(IToolRunner runner, IApprovedProfile profiles, Func<string, string?> environment) : IMetaGatePort
{
    private static readonly TimeSpan _listTimeout = TimeSpan.FromSeconds(20);

    // why: a gate builds and tests, so it gets most of the block activity's hour (GraphActivityOptions.Block); the checks read and a merge fetches, merges and sweeps
    private static readonly Dictionary<MetaGateAction, (string Verb, TimeSpan Timeout)> _verbs = new()
    {
        [MetaGateAction.Check] = ("merge-check", TimeSpan.FromMinutes(2)),
        [MetaGateAction.Gate] = ("gate-run", TimeSpan.FromMinutes(55)),
        [MetaGateAction.Merge] = ("merge-run", TimeSpan.FromMinutes(10)),
    };

    private static readonly Dictionary<string, string?> _noLaneVariables = new(StringComparer.Ordinal) { ["AW_META_TEAM"] = null, ["AW_META_LANE"] = null };

    private readonly MetaGateKeyedLock _gateLocks = new();

    public async ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var latest = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        if (latest.Value?.Profile.Repos?.FirstOrDefault(r => string.Equals(r.Name, ask.Repo, StringComparison.Ordinal))?.Path is not { Length: > 0 } path)
        {
            return Failed($"the repo '{ask.Repo}' is not in the profile's repos (fix: add it, or name another)");
        }

        var repo = Normal(path);
        var program = Home.AwMetaTeamReader.Program(environment);
        // why: each aw-meta call blocks until it ends and a gate runs for many minutes, so the calls leave the caller's thread
        var team = await Task.Run(() => FindTeam(program, repo, ask.Team, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (team.IsError)
        {
            return team.Error;
        }

        if (team.Value.Chosen is not { } chosen)
        {
            return MetaGateVerdict.NoTeam(team.Value.Why);
        }

        Task<Result<MetaGateVerdict>> RunVerb() => Task.Run(() => RunVerbBlocking(program, chosen, repo, ask, cancellationToken), cancellationToken);
        return ask.Action == MetaGateAction.Check
            ? await RunVerb().ConfigureAwait(false)
            : await _gateLocks.Run((chosen.Name, ask.Pr), RunVerb, cancellationToken).ConfigureAwait(false);
    }

    private Result<MetaGateVerdict> RunVerbBlocking(string program, Chosen chosen, string repo, MetaGateAsk ask, CancellationToken cancellationToken)
    {
        var (verb, timeout) = _verbs[ask.Action];
        var pr = ask.Pr.ToString(CultureInfo.InvariantCulture);
        string[] arguments = chosen.Legacy ? [verb, pr, "--json"] : [verb, pr, "--json", "--team", chosen.Name];
        var run = runner.Run(program, arguments, timeout, new ToolRunOptions(Environment: _noLaneVariables, WorkingDirectory: repo), cancellationToken);
        if (run.Outcome == ToolOutcome.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (run.Outcome == ToolOutcome.Missing && !Directory.Exists(repo))
        {
            return Failed($"the repo folder '{repo}' does not exist, so aw-meta {verb} could not start");
        }

        if (Problem(run, verb) is { } problem)
        {
            return Failed(problem);
        }

        try
        {
            using var document = JsonDocument.Parse(run.Output);
            return ask.Action switch
            {
                MetaGateAction.Check => CheckVerdict(chosen.Name, document.RootElement),
                MetaGateAction.Gate => GateVerdict(chosen.Name, document.RootElement.GetProperty("gate")),
                MetaGateAction.Merge => MergeVerdict(chosen.Name, document.RootElement),
                _ => throw new ArgumentOutOfRangeException(nameof(ask), ask.Action, "a verb this bridge does not know"),
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return Failed($"aw-meta {verb} printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    // The team whose config names the repo: the named one (it must gate the repo), else the only one; none (with why) when no team does or aw-meta is not installed.
    private Result<(Chosen? Chosen, string Why)> FindTeam(string program, string repo, string? named, CancellationToken cancellationToken)
    {
        var list = runner.Run(program, ["team-list", "--json"], _listTimeout, new ToolRunOptions(Environment: _noLaneVariables), cancellationToken);
        if (list.Outcome == ToolOutcome.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (list.Outcome == ToolOutcome.Missing)
        {
            return (null, $"aw-meta is not installed ({program} is not on the PATH), so no team gates {repo}");
        }

        if (Problem(list, "team-list") is { } problem)
        {
            return Failed(problem);
        }

        var found = Teams(list.Output, repo);
        if (found.IsError)
        {
            return found.Error;
        }

        var teams = found.Value;
        if (named is not null)
        {
            var at = teams.FindIndex(t => string.Equals(t.Name, named, StringComparison.Ordinal));
            return at >= 0 ? ((Chosen?)teams[at], string.Empty) : Failed($"the aw-meta team '{named}' does not gate {repo} (aw-meta team-list shows each team's repo)");
        }

        return teams.Count switch
        {
            0 => (null, $"no aw-meta team gates {repo}"),
            1 => ((Chosen?)teams[0], string.Empty),
            _ => Failed($"several aw-meta teams gate {repo} ({string.Join(", ", teams.Select(static t => t.Name))}); set the node's 'team'"),
        };
    }

    // The teams of 'team-list --json' whose config names the repo's folder.
    private static Result<List<Chosen>> Teams(string json, string repo)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.GetProperty("teams").EnumerateArray().Where(t => Gates(t, repo)).Select(static t => new Chosen(Text(t, "name"), IsLegacy(t))).ToList();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return Failed($"aw-meta team-list printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    // The team a call names: its name, and whether it is the legacy flat layout (no teams/<name> folder, so no '--team').
    private readonly record struct Chosen(string Name, bool Legacy);

    private static bool Gates(JsonElement team, string repo) =>
        team.TryGetProperty("repo", out var path) && path.GetString() is { } text && Path.IsPathRooted(text) && string.Equals(Normal(text), repo, StringComparison.Ordinal);

    private static bool IsLegacy(JsonElement team) =>
        team.TryGetProperty("layout", out var layout) && string.Equals(layout.GetString(), "legacy", StringComparison.Ordinal);

    // merge-check: {pr, ready, checks[]}
    private static MetaGateVerdict CheckVerdict(string team, JsonElement root)
    {
        var ready = root.GetProperty("ready").GetBoolean();
        return new MetaGateVerdict(ready ? MetaGateOutcome.Passed : MetaGateOutcome.Failed, team, $"#{Pr(root)} is {(ready ? "ready" : "not ready")} to merge", Checks(root));
    }

    // gate-run: {gate: {pr, run, steps[{name, verdict, log}], verdict}}, verdicts Pass, Fail or Conflict
    private static MetaGateVerdict GateVerdict(string team, JsonElement gate)
    {
        var verdict = gate.GetProperty("verdict").GetString() ?? throw new FormatException("the gate has no verdict");
        var steps = gate.GetProperty("steps").EnumerateArray().Select(static s => new MetaGateCheck(Text(s, "name"), Pass(s.GetProperty("verdict").GetString()), Text(s, "log"))).ToList();
        var run = gate.TryGetProperty("run", out var number) && number.ValueKind == JsonValueKind.Number ? number.GetInt32().ToString(CultureInfo.InvariantCulture) : "?";
        return new MetaGateVerdict(Pass(verdict) ? MetaGateOutcome.Passed : MetaGateOutcome.Failed, team, $"gate run {run} of #{Pr(gate)}: {verdict.ToUpperInvariant()}", steps);
    }

    // merge-run: {pr, merged, checks[], sha, queued, position}; a pull request GitHub's merge queue took counts as passed
    private static MetaGateVerdict MergeVerdict(string team, JsonElement root)
    {
        var merged = root.GetProperty("merged").GetBoolean();
        var queued = root.TryGetProperty("queued", out var q) && q.ValueKind == JsonValueKind.True;
        var sha = merged && root.TryGetProperty("sha", out var s) ? s.GetString() : null;
        var detail = merged ? $"merged #{Pr(root)}; main is now {sha}" : queued ? $"#{Pr(root)} is in GitHub's merge queue; the merge lands later" : $"#{Pr(root)} was not merged";
        return new MetaGateVerdict(merged || queued ? MetaGateOutcome.Passed : MetaGateOutcome.Failed, team, detail, Checks(root), sha);
    }

    private static string Pr(JsonElement element) => element.GetProperty("pr").GetInt32().ToString(CultureInfo.InvariantCulture);

    private static string Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static bool Pass(string? verdict) => string.Equals(verdict, "Pass", StringComparison.OrdinalIgnoreCase);

    private static List<MetaGateCheck> Checks(JsonElement root) =>
        root.TryGetProperty("checks", out var checks) && checks.ValueKind == JsonValueKind.Array
            ? [.. checks.EnumerateArray().Select(static c => new MetaGateCheck(Text(c, "name"), c.GetProperty("ok").GetBoolean(), Text(c, "detail")))]
            : [];

    // why: stderr is never printed whole (ToolRun.Error); aw-meta's first line starts with its error code, which is safe to name
    private static string? Problem(ToolRun run, string verb) => run.Outcome switch
    {
        ToolOutcome.Exited when run.ExitCode is 0 or 1 => null,
        ToolOutcome.Exited => string.Create(CultureInfo.InvariantCulture, $"aw-meta {verb} exited {run.ExitCode}{(ErrorCode(run.Error) is { } code ? $" ({code})" : string.Empty)}"),
        ToolOutcome.Missing => $"aw-meta went missing before {verb} ran",
        ToolOutcome.TimedOut => $"aw-meta {verb} ran past its time limit",
        ToolOutcome.Cancelled => $"aw-meta {verb} was cancelled",
        _ => $"aw-meta {verb} ended with an outcome this build does not know",
    };

    // 'AW-META-' and three digits at the very start of stderr, else null
    private static string? ErrorCode(string error)
    {
        const string Prefix = "AW-META-";
        return error.Length >= Prefix.Length + 3 && error.StartsWith(Prefix, StringComparison.Ordinal) && !error.AsSpan(Prefix.Length, 3).ContainsAnyExceptInRange('0', '9')
            ? error[..(Prefix.Length + 3)]
            : null;
    }

    private static string Normal(string path) => Path.TrimEndingDirectorySeparator(RealPath.Of(path) ?? Path.GetFullPath(path));

    private static Error Failed(string message) => SindriErrors.GraphBlockFailed.With(message);
}
