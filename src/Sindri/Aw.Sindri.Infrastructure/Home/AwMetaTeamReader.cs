using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Home;

/// <summary>
/// <see cref="IMetaTeamReader"/> over the aw-meta program (AW_SINDRI_AW_META, else 'aw-meta' on the PATH), run through <see cref="IToolRunner"/> with an argument list and no shell:
/// 'lanes-context --json', 'status --json', 'usage --json' and 'team-list --json'. 'lanes-context' and 'usage' exit 1 when something needs attention and still print JSON, so exit 0
/// and 1 both parse stdout; a missing program, a timeout, any other exit or JSON that does not parse makes the whole read unavailable (home spec §8, 'lanes-unavailable').
/// 'team-list' is optional: without it the read has no repository directory. For Boards (D12) it is the fallback of the meta.db reader: 'owner --json --all' for the open
/// and the answered questions and 'status --json' for one pull request's gate, each with '--team &lt;team&gt;' when a team is named (checked by <see cref="MetaQueryRules"/> first).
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

    // why: each aw-meta call blocks for up to the timeout and the scheduler runs a service inline, so the read leaves the caller's thread
    public async ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken) =>
        await Task.Run(() => ReadBlocking(cancellationToken), cancellationToken).ConfigureAwait(false);

    private MetaTeamRead ReadBlocking(CancellationToken cancellationToken)
    {
        var program = Program();
        var answers = new List<string>();
        foreach (var command in _required)
        {
            var (output, problem) = Run(program, [command, "--json"], cancellationToken);
            if (problem is not null)
            {
                return MetaTeamRead.NotAvailable(problem);
            }

            answers.Add(output);
        }

        var (teamList, teamProblem) = Run(program, ["team-list", "--json"], cancellationToken);
        return Parse(answers, teamProblem is null ? teamList : null);
    }

    public async ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken) =>
        MetaQueryRules.TeamProblem(team) is { } refused
            ? MetaBoardRead.Empty(team, MetaReadOutcome.Refused, refused)
            : await Task.Run(() => ReadBoardBlocking(team, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken) =>
        (MetaQueryRules.TeamProblem(team) ?? MetaQueryRules.PrProblem(pr)) is { } refused
            ? MetaPrGate.Empty(pr, team, MetaReadOutcome.Refused, refused)
            : await Task.Run(() => ReadPrGateBlocking(team, pr, cancellationToken), cancellationToken).ConfigureAwait(false);

    private MetaBoardRead ReadBoardBlocking(string? team, CancellationToken cancellationToken)
    {
        var (output, problem) = Run(Program(), [.. WithTeam("owner", team), "--all"], cancellationToken);
        if (problem is not null)
        {
            return MetaBoardRead.Empty(team, MetaReadOutcome.Unavailable, problem);
        }

        try
        {
            var questions = AwMetaJson.OwnerQuestions(output);
            return new MetaBoardRead(team, MetaReadOutcome.Cli, [.. questions.Where(static q => q.Answer is null)], [], [], Problem: null)
            {
                AnsweredQuestions = [.. questions.Where(static q => q.Answer is not null).OrderBy(static q => q.Number).TakeLast(MetaBoardRead.MaxAnswered)],
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return MetaBoardRead.Empty(team, MetaReadOutcome.Unavailable, $"aw-meta printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    private MetaPrGate ReadPrGateBlocking(string? team, int pr, CancellationToken cancellationToken)
    {
        var (output, problem) = Run(Program(), WithTeam("status", team), cancellationToken);
        if (problem is not null)
        {
            return MetaPrGate.Empty(pr, team, MetaReadOutcome.Unavailable, problem);
        }

        try
        {
            return AwMetaJson.PrGate(output, pr, team);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)   // boundary: aw-meta's JSON is outside text
        {
            return MetaPrGate.Empty(pr, team, MetaReadOutcome.Unavailable, $"aw-meta printed JSON this build can't read ({e.GetType().Name})");
        }
    }

    // why: the team was checked by MetaQueryRules, so it can't pass as another option; aw-meta takes --team anywhere on the line
    private static string[] WithTeam(string command, string? team) => team is null ? [command, "--json"] : [command, "--json", "--team", team];

    private string Program() => environment(ProgramVariable) is { Length: > 0 } set ? set : "aw-meta";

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

    private (string Output, string? Problem) Run(string program, string[] arguments, CancellationToken cancellationToken)
    {
        var command = arguments[0];
        var run = runner.Run(program, arguments, _timeout, options: null, cancellationToken);
        return run.Outcome switch
        {
            ToolOutcome.Missing => ("", $"{program} is not on the PATH (set {ProgramVariable} or install aw-meta)"),
            ToolOutcome.TimedOut => ("", $"aw-meta {command} ran past {_timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s"),
            ToolOutcome.Exited when run.ExitCode is 0 or 1 => (run.Output, null),
            ToolOutcome.Exited => ("", string.Create(CultureInfo.InvariantCulture, $"aw-meta {command} exited {run.ExitCode}")),
            ToolOutcome.Cancelled => ("", $"aw-meta {command} was cancelled"),
            _ => ("", $"aw-meta {command} ended with an outcome this build does not know"),
        };
    }
}
