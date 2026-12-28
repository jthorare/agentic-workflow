using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.StartSession;

/// <summary>
/// Starts a one-off session (agents spec §15.8): checks the act id and the prompt, runs the checks (<see cref="StartPreflight"/>), makes the worktree and the session (<see cref="StartLaunch"/>) and records
/// an 'agent.op' event keyed by the act id (<see cref="StartRecord"/>). Only a 2xx is stored: a refusal, or a failure after the worktree was made, removes the half-made session and worktree and leaves the act
/// id free. A replayed act id after a 2xx starts nothing, also after a restart: it answers the first result while that session is there,
/// and SND-AGENT-021 once it has ended. A session of this act id that runs with no stored start is taken over.
/// Once the checks passed, the start no longer follows the caller's connection (<see cref="DetachedStart"/>).
/// </summary>
/// <param name="preflight">The checks before the start.</param>
/// <param name="start">Makes the worktree and the session.</param>
/// <param name="record">Writes the event and the remembered choice.</param>
/// <param name="panes">The socket of the started session.</param>
/// <param name="host">Says whether the session of an earlier try is still there.</param>
/// <param name="book">The stored starts.</param>
/// <param name="callers">The caller: a person, at the computer or on a paired device, or an agent session may start an agent.</param>
internal sealed partial class StartSessionService(StartPreflight preflight, DetachedStart start, StartRecord record, ISessionPanes panes, ISessionHost host, IStartedSessions book, ICallerContextAccessor callers)
    : IService<StartSessionRequest, StartedSession>
{
    internal const int MaxPrompt = 8000;

    public async ValueTask<Result<StartedSession>> Handle(StartSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPaired(callers, "starting an agent") is { } refusal)
        {
            return refusal;
        }

        if (!request.ActId.IsInitialized() || request.ActId.Value is not { } actId || !ActIdShape.IsMatch(actId))
        {
            return SindriErrors.InvalidInput.With("actId is 8 to 32 characters of a-z and 0-9");
        }

        if (request.Prompt is { Length: > MaxPrompt } prompt)
        {
            return SindriErrors.AgentPromptTooLong.With($"the prompt is {prompt.Length} characters; the most is {MaxPrompt}");
        }

        using var hold = await book.Enter(request.ActId, cancellationToken).ConfigureAwait(false);
        var found = await book.Find(request.ActId, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            // why: an unread row is not a new key; the ledger's own words may say a folder, which a phone never gets
            return SindriErrors.LedgerUnavailable.With("the stored starts can't be read, so nothing was started; try again");
        }

        if (found.Value is { } first)
        {
            return await Replay(actId, first, cancellationToken).ConfigureAwait(false);   // before every check: a repeat makes nothing
        }

        var started = await Start(request, actId, cancellationToken).ConfigureAwait(false);
        return started.IsError ? ForCaller(started.Error, request) : started;
    }

    // why: the folder-gone message, an agent's fix command and git's and tmux's lines say folders of this computer; a paired device gets the code and plain words
    private Error ForCaller(Error error, StartSessionRequest request)
    {
        if (callers.Current is not { Class: CallerClass.RemoteHuman } || !error.Message.Contains('/', StringComparison.Ordinal))
        {
            return error;
        }

        if (error.Code == SindriErrors.AgentRepoUnusable.Code)
        {
            return SindriErrors.AgentRepoUnusable.With($"{request.Repo.Value} can't be used; check it on the computer");
        }

        if (error.Code == SindriErrors.AgentNotReady.Code)
        {
            return SindriErrors.AgentNotReady.With($"{request.Agent.Value} is not ready on the computer; fix it there");
        }

        return error.Code == SindriErrors.AgentStartFailed.Code ? SindriErrors.AgentStartFailed.With("the session could not be started; see Sindri on the computer") : error;
    }

    private async ValueTask<Result<StartedSession>> Start(StartSessionRequest request, string actId, CancellationToken cancellationToken)
    {
        if (record.Grant() is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var plan = await preflight.Check(request, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        var left = await Left(actId, StartLaunch.Mark(request.Agent, plan.Value.RepoPath), cancellationToken).ConfigureAwait(false);
        if (left.IsError)
        {
            return left.Error;
        }

        if (left.Value is { } running)
        {
            return await Stored(request, actId, running, grant).ConfigureAwait(false);
        }

        // why: from here on things are made, so the start no longer takes the caller's token
        var launched = await start.Run(request, plan.Value, actId).ConfigureAwait(false);
        if (launched.IsError)
        {
            // why: a conflict is a session of this name that lives and whose pane tmux did not say
            return launched.Error.Kind == ErrorKind.Conflict ? SindriErrors.AgentStartFailed.With(launched.Error.Message) : launched.Error;
        }

        return await Stored(request, actId, launched.Value, grant).ConfigureAwait(false);
    }

    private async ValueTask<Result<StartedSession>> Stored(StartSessionRequest request, string actId, StartedEntry entry, LeaseGrant grant)
    {
        book.Keep(request.ActId, entry);
        await record.Write(request, actId, entry, grant).ConfigureAwait(false);
        return Answer(actId, entry.Pane);
    }

    /// <summary>
    /// What an earlier try left under this act id with no stored start (Sindri stopped after tmux started and before the event was written): null when there is nothing, the entry to take over when its agent runs,
    /// an error when its agent has ended, is another one, or tmux can't say. Its worktree is not known.
    /// </summary>
    private async ValueTask<Result<StartedEntry?>> Left(string actId, string mark, CancellationToken cancellationToken)
    {
        var session = Session(actId);
        var running = await panes.Running(session, cancellationToken).ConfigureAwait(false);
        if (running is null)
        {
            return CantTell();
        }

        if (running == false)
        {
            // why: a dead pane stays (remain-on-exit) and holds the name; a host with no tmux has no session
            return await host.PresenceOrNoHost(session, cancellationToken).ConfigureAwait(false) switch
            {
                false => (StartedEntry?)null,
                true => Ended(),
                null => CantTell(),
            };
        }

        var made = await panes.StartMark(session, cancellationToken).ConfigureAwait(false);
        if (made is not null && !string.Equals(made, mark, StringComparison.Ordinal))
        {
            return SindriErrors.AgentStartEnded.With("this start key is in use by an agent in another repo or of another kind, so nothing was started; start again");
        }

        if (made is null || await panes.PaneId(session, cancellationToken).ConfigureAwait(false) is not { } pane)
        {
            return CantTell();
        }

        return new StartedEntry(pane, Worktree: null);
    }

    private HostRef Session(string actId) => new(host.Kind, "sindri-" + actId);

    private static Error Ended() => SindriErrors.AgentStartEnded.With("the agent this start made has ended, so nothing new was started; start again for a new agent");

    private static Error CantTell() => SindriErrors.AgentPaneUnknown.With("tmux can't be asked about this start's session now, so nothing was started; try again");

    /// <summary>The answer to a repeated act id. A computer restart ends the session and keeps the stored start: its old answer would point at nothing, and a new start would be a second agent nobody asked for.</summary>
    private async ValueTask<Result<StartedSession>> Replay(string actId, StartedEntry first, CancellationToken cancellationToken) =>
        await panes.Running(Session(actId), cancellationToken).ConfigureAwait(false) switch
        {
            true => Answer(actId, first.Pane),
            false => Ended(),
            null => CantTell(),
        };

    private StartedSession Answer(string actId, TmuxPaneId pane) =>
        new(SessionId.From("sindri-" + actId), ActId.From(actId), "starting",
            callers.Current is { Class: CallerClass.RemoteHuman } ? null : new StartedHost(panes.Socket, "sindri-" + actId, pane.Value));   // why: a phone never gets the tmux socket

    [GeneratedRegex("^[a-z0-9]{8,32}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ActIdShape { get; }
}
