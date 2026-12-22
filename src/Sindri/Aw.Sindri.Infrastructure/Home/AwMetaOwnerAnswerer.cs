using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Home;

/// <summary>
/// <see cref="IMetaOwnerAnswerer"/> over the aw-meta program (the same lookup as <see cref="AwMetaTeamReader"/>), run through <see cref="IToolRunner"/> with an argument list and no shell:
/// 'owner-answer q&lt;n&gt; --answer &lt;text&gt; --json --team &lt;team&gt;'. Exit 0 is recorded; any other outcome is a refusal that names what happened and never echoes aw-meta's output.
/// </summary>
/// <param name="runner">Runs aw-meta.</param>
/// <param name="environment">Reads AW_SINDRI_AW_META.</param>
internal sealed class AwMetaOwnerAnswerer(IToolRunner runner, Func<string, string?> environment) : IMetaOwnerAnswerer
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);

    // why: each aw-meta call blocks for up to the timeout, so the write leaves the caller's thread
    public async ValueTask<Result<string>> Answer(string team, int number, string text, CancellationToken cancellationToken)
    {
        if (MetaQueryRules.TeamProblem(team) is { } refused)
        {
            return SindriErrors.InvalidInput.With(refused);
        }

        string[] arguments = ["owner-answer", "q" + number.ToString(CultureInfo.InvariantCulture), "--answer", text, "--json", "--team", team];
        var program = AwMetaTeamReader.Program(environment);
        var run = await Task.Run(() => runner.Run(program, arguments, _timeout, options: null, cancellationToken), cancellationToken).ConfigureAwait(false);
        return run.Outcome switch
        {
            ToolOutcome.Exited when run.ExitCode == 0 => "recorded",
            ToolOutcome.Exited => SindriErrors.HomeActionRefused.With(string.Create(CultureInfo.InvariantCulture, $"aw-meta owner-answer exited {run.ExitCode}, so nothing was recorded (fix: run it yourself: aw-meta owner-answer q{number} --team {team} --answer \"<text>\")")),
            ToolOutcome.Missing => SindriErrors.HomeActionRefused.With($"{program} is not on the PATH (set {AwMetaTeamReader.ProgramVariable} or install aw-meta); nothing was recorded"),
            ToolOutcome.TimedOut => SindriErrors.HomeActionRefused.With("aw-meta owner-answer ran past its time limit; the answer may or may not be recorded (fix: read the question again)"),
            ToolOutcome.Cancelled => SindriErrors.HomeActionRefused.With("aw-meta owner-answer did not finish; nothing was recorded"),
            _ => SindriErrors.HomeActionRefused.With("aw-meta owner-answer ended in a way Sindri does not know; nothing was recorded"),
        };
    }
}
