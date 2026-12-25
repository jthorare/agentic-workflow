using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Home;

/// <summary>
/// <see cref="IMetaTeamReader"/> over the aw-meta program (AW_SINDRI_AW_META when it is a fully qualified path, else 'aw-meta' on the PATH — relative overrides are ignored so a shared lookup cannot run a repo-local binary when a caller sets a repo WorkingDirectory), run through <see cref="IToolRunner"/> with an argument list and no shell:
/// 'lanes-context --json', 'status --json', 'usage --json' and 'team-list --json'. 'lanes-context' and 'usage' exit 1 when something needs attention and still print JSON, so exit 0
/// and 1 both parse stdout; a missing program, a timeout, any other exit or JSON that does not parse makes the whole read unavailable (home spec §8, 'lanes-unavailable').
/// A missing program, and a command that exits otherwise on a box whose 'team-list' is empty, also say that aw-meta is not set up (issue 5250).
/// 'team-list' is optional: without it the read has no repository directory. For Boards (D12) it is the fallback of the meta.db reader: 'owner --json --all' for the open
/// and the answered questions and 'status --json' for one pull request's gate, each with '--team &lt;team&gt;' when a team is named (checked by <see cref="MetaQueryRules"/> first).
/// 'owner' does not print its team, so a board read that names none asks 'team-list' which team is selected and then reads that one by name.
/// </summary>
/// <param name="runner">Runs aw-meta.</param>
/// <param name="environment">Reads AW_SINDRI_AW_META.</param>
internal sealed class AwMetaTeamReader(IToolRunner runner, Func<string, string?> environment) : IMetaTeamReader
{
    /// <summary>The environment variable naming the aw-meta program.</summary>
    internal const string ProgramVariable = "AW_SINDRI_AW_META";

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);

    // why: the order Parse reads them in; team-list is optional and read after
    private static readonly string[] _required = ["lanes-context", "status", "usage"];
    private static readonly string[] _teamList = ["team-list", "--json"];

    // why: each aw-meta call blocks for up to the timeout and the scheduler runs a service inline, so the read leaves the caller's thread
    public async ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken) =>
        await Task.Run(() => ReadBlocking(cancellationToken), cancellationToken).ConfigureAwait(false);

    private MetaTeamRead ReadBlocking(CancellationToken cancellationToken)
    {
        var program = Program();
        var answers = new List<string>();
        foreach (var command in _required)
        {
            var answer = RunForTeam(program, [command, "--json"], cancellationToken);
            if (answer.Problem is { } problem)
            {
                return answer.NotSetUp ? MetaTeamRead.NoTeam(problem) : MetaTeamRead.NotAvailable(problem);
            }

            answers.Add(answer.Output);
        }

        var teamList = Run(program, _teamList, cancellationToken);
        return Parse(answers, teamList.Problem is null ? teamList.Output : null);
    }

    public async ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken) =>
        MetaQueryRules.TeamProblem(team) is { } refused
            ? MetaBoardRead.Empty(team, MetaReadOutcome.Refused, refused)
            : await Task.Run(() => ReadBoardBlocking(team, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken) =>
        (MetaQueryRules.TeamProblem(team) ?? MetaQueryRules.PrProblem(pr)) is { } refused
            ? MetaPrGate.Empty(pr, team, MetaReadOutcome.Refused, refused)
            : await Task.Run(() => ReadPrGateBlocking(team, pr, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async ValueTask<MetaTeamsRead> ReadLiveTeams(CancellationToken cancellationToken) =>
        await Task.Run(() => ReadLiveTeamsBlocking(cancellationToken), cancellationToken).ConfigureAwait(false);

    private MetaBoardRead ReadBoardBlocking(string? team, CancellationToken cancellationToken)
    {
        var name = team ?? Selected(cancellationToken);
        string[] arguments = [.. WithTeam("owner", name), "--all"];
        var answer = name is null ? RunForTeam(Program(), arguments, cancellationToken) : Run(Program(), arguments, cancellationToken);
        if (answer.Problem is { } problem)
        {
            return MetaBoardRead.Empty(team, answer.NotSetUp ? MetaReadOutcome.NotSetUp : MetaReadOutcome.Unavailable, problem);
        }

        try
        {
            var questions = AwMetaJson.OwnerQuestions(answer.Output);
            return new MetaBoardRead(name, MetaReadOutcome.Cli, [.. questions.Where(static q => q.Answer is null)], [], [], Problem: null)
            {
                AnsweredQuestions = [.. questions.Where(static q => q.Answer is not null).OrderBy(static q => q.Number).TakeLast(MetaBoardRead.MaxAnswered)],
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return MetaBoardRead.Empty(team, MetaReadOutcome.Unavailable, $"aw-meta printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    // The team a command without '--team' acts on, or null when aw-meta doesn't say.
    private string? Selected(CancellationToken cancellationToken)
    {
        var teams = Run(Program(), _teamList, cancellationToken);
        return teams.Problem is null ? AwMetaJson.SelectedName(teams.Output) : null;
    }

    private MetaTeamsRead ReadLiveTeamsBlocking(CancellationToken cancellationToken)
    {
        var answer = Run(Program(), _teamList, cancellationToken);
        if (answer.Problem is { } problem)
        {
            return MetaTeamsRead.Empty(answer.NotSetUp ? MetaReadOutcome.NotSetUp : MetaReadOutcome.Unavailable, problem);
        }

        try
        {
            return AwMetaJson.LiveTeams(answer.Output) is { } live
                ? new MetaTeamsRead(MetaReadOutcome.Cli, live)
                : MetaTeamsRead.Empty(MetaReadOutcome.NotSetUp, "aw-meta has no team on this box");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return MetaTeamsRead.Empty(MetaReadOutcome.Unavailable, $"aw-meta printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    private MetaPrGate ReadPrGateBlocking(string? team, int pr, CancellationToken cancellationToken)
    {
        var answer = Run(Program(), WithTeam("status", team), cancellationToken);
        if (answer.Problem is { } problem)
        {
            return MetaPrGate.Empty(pr, team, MetaReadOutcome.Unavailable, problem);
        }

        try
        {
            return AwMetaJson.PrGate(answer.Output, pr, team);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return MetaPrGate.Empty(pr, team, MetaReadOutcome.Unavailable, $"aw-meta printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    // why: the team was checked by MetaQueryRules, so it can't pass as another option; aw-meta takes --team anywhere on the line
    private static string[] WithTeam(string command, string? team) => team is null ? [command, "--json"] : [command, "--json", "--team", team];

    private string Program() => Program(environment);

    /// <summary>The aw-meta program to run: <see cref="ProgramVariable"/> when it is a fully qualified path, else 'aw-meta' on the PATH.</summary>
    internal static string Program(Func<string, string?> environment) =>
        environment(ProgramVariable) is { Length: > 0 } set && Path.IsPathFullyQualified(set) ? set : "aw-meta";

    private static MetaTeamRead Parse(List<string> answers, string? teamList)
    {
        try
        {
            return AwMetaJson.Parse(answers[0], answers[1], answers[2], teamList);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text; a shape this build doesn't know is 'unavailable', never a crash
        {
            return MetaTeamRead.NotAvailable($"aw-meta printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    // why: on a box with no team every team command exits 2, as it does when several teams exist and none is selected, or on a real failure. Only an empty team-list tells
    // "no team" apart. Teams that exist but are not live stay a failure: team-list prints live: false for a stopped team, a damaged meta.db and an unreadable sessions folder alike.
    private Answer RunForTeam(string program, string[] arguments, CancellationToken cancellationToken)
    {
        var answer = Run(program, arguments, cancellationToken);
        return answer.BadExit && Run(program, _teamList, cancellationToken) is { Problem: null } teams && AwMetaJson.HasNoTeam(teams.Output)
            ? new Answer("", "aw-meta has no team on this box", NotSetUp: true)
            : answer;
    }

    private Answer Run(string program, string[] arguments, CancellationToken cancellationToken)
    {
        var command = arguments[0];
        var run = runner.Run(program, arguments, _timeout, options: null, cancellationToken);
        return run.Outcome switch
        {
            ToolOutcome.Missing => new("", $"{program} is not on the PATH (set {ProgramVariable} or install aw-meta)", NotSetUp: true),
            ToolOutcome.TimedOut => new("", $"aw-meta {command} ran past {_timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s"),
            ToolOutcome.Exited when run.ExitCode is 0 or 1 => new(run.Output),
            ToolOutcome.Exited => new("", string.Create(CultureInfo.InvariantCulture, $"aw-meta {command} exited {run.ExitCode}"), BadExit: true),
            ToolOutcome.Cancelled => new("", $"aw-meta {command} was cancelled"),
            _ => new("", $"aw-meta {command} ended with an outcome this build does not know"),
        };
    }

    // One command's stdout, or why there is none: BadExit for an exit code other than 0 and 1, NotSetUp when aw-meta is missing or has no team.
    private readonly record struct Answer(string Output, string? Problem = null, bool NotSetUp = false, bool BadExit = false);
}
