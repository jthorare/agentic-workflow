using System.Globalization;
using Aw.Meta.Features.ProblemSync;

namespace Aw.Meta.Host.Commands;

/// <summary>
/// The 'problem-sync' command, run by the Stop hook for a session that has a retry guard state file: it appends problem events for
/// what changed since its last run and prints nothing when nothing did. It never blocks a stop: exit 0 even when the state file
/// cannot be used (the warning is printed), 2 only for a session id that is not a plain id.
/// </summary>
internal static class ProblemSyncCommand
{
    internal static CommandEntry Entry { get; } = new(
        "problem-sync",
        new CommandSpec("problem-sync --session <session id> [--json]", ["session"], [], []),
        NeedsConfig: false,   // any session may have a retry guard file, with or without a team
        static context => CommandOutput.Call<SyncProblemsRequest, SyncProblemsResponse>(context, new SyncProblemsRequest(context.Line.Value("session")), Text));

    private static string Text(SyncProblemsResponse response)
    {
        if (response.Warning is { } warning)
        {
            return "problem-sync: " + warning;
        }

        var written = response.Opened + response.Changed + response.Escalated + response.Resolved + response.Overridden;
        return written == 0
            ? string.Empty
            : string.Create(
                CultureInfo.InvariantCulture,
                $"problem-sync: opened {response.Opened}, changed {response.Changed}, escalated {response.Escalated}, resolved {response.Resolved}, overridden {response.Overridden}");
    }
}
