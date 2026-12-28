using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Keeps the Mate across control plane restarts (issue 5966). <see cref="Recover"/> runs once after a start of the control plane: a Mate that was wanted
/// comes back on its last conversation with a new forwarder and secret, and one the owner ended, or whose agent ended, stays as it is.
/// <see cref="Observe"/> runs on a slow tick: it records the agent's own conversation id as the session collector sees it, and that the Mate ended.
/// </summary>
internal sealed class MateKeeper(MateRunner runner, MateSeat seat, IMateRecordStore records, IMateLaunch launch, ISessionSnapshot snapshot, ISindriHome home, MateStarts starts)
{
    private readonly string _folder = home.Path.TrimEnd('/') + "/" + MateSession.FolderName;

    /// <summary>Brings a wanted Mate back after the control plane started.</summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The started Mate's status; null when nothing was to do; SND-MATE-003 while the forwarder can't listen yet and SND-MATE-008 while Rex or tmux don't answer (nothing was stopped or started), or why the start failed.</returns>
    internal async ValueTask<Result<MateStatus?>> Recover(CancellationToken cancellationToken)
    {
        await MateStartGate.One.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = records.Load();
            if (loaded.IsError)
            {
                return loaded.Error;   // a record that can't be read is said, not passed over: nothing is started or stopped
            }

            // A launch minted in this process means a start already ran here: that Mate has a live secret and is left alone.
            if (launch.Current is not null || loaded.Value is not { Wanted: true } record)
            {
                return Results.Success<MateStatus?>(value: null);
            }

            if (await Returns(record, cancellationToken).ConfigureAwait(false) is not { } returns)
            {
                return SindriErrors.MateStandingUnknown.With("Sindri can't tell whether the Mate is running, so it started none");   // the record stays wanted
            }

            if (!returns)
            {
                var saved = records.Save(record with { Wanted = false });
                return saved.IsError ? saved.Error : Results.Success<MateStatus?>(value: null);
            }

            // A live session is replaced, not kept: its MCP config names the old forwarder's port, and its secret is gone.
            var started = await runner.Replace(Seen() is { } seen ? record with { Agent = seen.Provider, Conversation = seen.Id } : record, cancellationToken).ConfigureAwait(false);
            return started.IsError ? started.Error : Results.Success<MateStatus?>(started.Value);
        }
        finally
        {
            _ = MateStartGate.One.Release();
        }
    }

    /// <summary>Records what the running Mate's conversation is, or that the Mate ended. It starts and stops nothing.</summary>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>Success or the error saving the record.</returns>
    internal async ValueTask<Result<Unit>> Observe(CancellationToken cancellationToken)
    {
        await MateStartGate.One.WaitAsync(cancellationToken).ConfigureAwait(false);   // behind a start that runs, so its record is not overwritten
        try
        {
            if (runner.Last() is not { Wanted: true } record)
            {
                return Unit.Value;
            }

            if (Seen() is { } seen)
            {
                if (record.Agent != seen.Provider || record.Conversation != seen.Id)
                {
                    return records.Save(record with { Agent = seen.Provider, Conversation = seen.Id });
                }
            }
            else if (await Returns(record with { Agent = null }, cancellationToken).ConfigureAwait(false) is false)
            {
                return records.Save(record with { Wanted = false });   // the owner ended it, or its agent ended: it stays stopped
            }

            return Unit.Value;
        }
        finally
        {
            _ = MateStartGate.One.Release();
        }
    }

    // A session whose agent ended stays stopped. With no session at all, only a Mate that a start recorded comes back (the computer restarted): a home whose
    // Mate is older than the record, and no longer runs, starts nothing.
    private static bool Returns(MateRecord record, MateSeatState at) => at.Alive || (!at.Exists && record.Agent is not null);

    // Asked twice before it counts as "does not return": one slow or wrong read must not end the record for good. Null when the hosts can't tell.
    private async ValueTask<bool?> Returns(MateRecord record, CancellationToken cancellationToken)
    {
        for (var asked = 0; asked < 2; asked++)
        {
            if (await seat.Confirm(cancellationToken).ConfigureAwait(false) is not { } at)
            {
                return null;
            }

            if (Returns(record, at))
            {
                return true;
            }
        }

        return false;
    }

    // The Mate's agent as the session collector sees it: the newest session whose working directory is the Mate's folder and whose id is the agent's own.
    // A pass from before the last start may still list the session that start replaced: its conversation must not be saved again.
    private SessionRef? Seen() => snapshot.Current is not { } pass || pass.ObservedAt < starts.Last ? null : pass.Sessions
        .Where(s => s.IdKnown && string.Equals(s.Cwd?.TrimEnd('/'), _folder, StringComparison.Ordinal) && OnTheMatesHost(s))
        .OrderByDescending(static s => s.StartedAt ?? s.Since)
        .FirstOrDefault()?.Ref;

    // Another agent opened in the Mate's folder is not the Mate: a session that tmux reports must be the Mate's own. One without tmux facts (Rex) passes.
    private static bool OnTheMatesHost(ObservedSession session) =>
        session.Host.Tmux?.Session is not { } name || string.Equals(name, MateSession.Name, StringComparison.Ordinal);
}
