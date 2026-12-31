using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The turns a launch's hooks reported, noted so that they outlive the hook's file and the session.</summary>
internal sealed partial class LaunchFileStore
{
    private const string HadTurnSuffix = ".had-turn";

    public DateTimeOffset? TurnEndedAt(LaunchId launch) => Noted(launch, MarkAt(LaunchFiles.TurnEndedName(launch)));

    public DateTimeOffset? TurnFailedAt(LaunchId launch) => Noted(launch, MarkAt(LaunchFiles.TurnFailedName(launch)));

    public bool BriefWaits(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.BriefSuffix) is not null;

    public bool HadTurn(LaunchId launch) =>
        MarkAt(launch.Value + HadTurnSuffix) is not null || MarkAt(LaunchFiles.TurnEndedName(launch)) is not null || MarkAt(LaunchFiles.TurnFailedName(launch)) is not null;

    // why: an agent with no start hook (codex, or one that ran before this version was installed) is never waited for
    public bool Started(LaunchId launch) =>
        !StepPolicyFile.AwaitsStart(options.PolicyDirectory, launch) ||
        MarkAt(LaunchFiles.StartedName(launch)) is not null || HadTurn(launch) || PromptedAt(launch) is not null || ToolRunning(launch) || BackgroundRunning(launch);

    // why: the hook deletes its file at the next prompt and the session's end deletes it too, so a turn once seen is noted
    private DateTimeOffset? Noted(LaunchId launch, DateTimeOffset? turn)
    {
        if (turn is not null && MarkAt(launch.Value + HadTurnSuffix) is null)
        {
            Mark(launch.Value + HadTurnSuffix, on: true);
        }

        return turn;
    }

    // why: not one of the per-launch files the session's end or the stale sweep removes: a later press must still know the conversation exists
    private static void NoteTurnBeforeDelete(LauncherOptions options, LaunchId launch)
    {
        if (!File.Exists(Path.Combine(options.LaunchesDirectory, LaunchFiles.TurnEndedName(launch)))
            && !File.Exists(Path.Combine(options.LaunchesDirectory, LaunchFiles.TurnFailedName(launch))))
        {
            return;
        }

        try
        {
            OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + HadTurnSuffix), []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // boundary: without the note the transcript look alone decides, as before the turn
        }
    }
}
