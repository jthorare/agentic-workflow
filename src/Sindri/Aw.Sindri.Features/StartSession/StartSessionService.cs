using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.StartSession;

/// <summary>
/// Starts a one-off session (agents spec §15.8): checks the act id and the prompt, runs the checks (<see cref="StartPreflight"/>), makes the worktree and the session (<see cref="StartLaunch"/>) and records
/// an 'agent.op' event keyed by the act id (<see cref="StartRecord"/>). Only a 2xx is stored: a refusal, or a failure after the worktree was made, removes the half-made session and worktree and leaves the act
/// id free. A replayed act id after a 2xx answers the first result and starts nothing.
/// Once the checks passed, the start no longer follows the caller's connection (issue 7039): a phone that leaves the app cuts it. It ends at <see cref="StartLimit"/> or when Sindri stops. A stop or the
/// limit while tmux starts ends the session, but can leave its new worktree; a process that is killed can leave both.
/// </summary>
/// <param name="preflight">The checks before the start.</param>
/// <param name="launch">Makes the worktree and the session.</param>
/// <param name="record">Writes the event and the remembered choice.</param>
/// <param name="panes">The socket of the started session.</param>
/// <param name="book">The stored starts.</param>
/// <param name="callers">The caller: a person, at the computer or on a paired device, or an agent session may start an agent.</param>
/// <param name="host">Ends the session of a start that was cut short.</param>
/// <param name="gate">Says when Sindri stops.</param>
/// <param name="clock">The clock of the start's limit.</param>
internal sealed partial class StartSessionService(StartPreflight preflight, StartLaunch launch, StartRecord record, ISessionPanes panes, IStartedSessions book, ICallerContextAccessor callers, ISessionHost host, ICommandGate gate, TimeProvider clock)
    : IService<StartSessionRequest, StartedSession>
{
    internal const int MaxPrompt = 8000;

    // why: longer than a worktree make may take by itself (30 min), so it only ends a start that hangs
    internal static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(35);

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
        return book.InMemory(request.ActId) is { } first
            ? Answer(actId, first.Pane)   // a replay after a 2xx: the first result, nothing started
            : await Start(request, actId, cancellationToken).ConfigureAwait(false);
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

        // why: from here on things are made, and a caller that goes away must not leave them half made
        using var limit = new CancellationTokenSource(StartLimit, clock);
        using var running = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, gate.Stopping);
        Result<StartedEntry> launched;
        try
        {
            launched = await launch.Run(request, plan.Value, actId, running.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (running.IsCancellationRequested)
        {
            return await CutShort(actId).ConfigureAwait(false);
        }

        if (launched.IsError)
        {
            return await Replayed(launched.Error, actId).ConfigureAwait(false);
        }

        book.Keep(request.ActId, launched.Value);
        await record.Write(request, actId, launched.Value, grant).ConfigureAwait(false);
        return Answer(actId, launched.Value.Pane);
    }

    /// <summary>A start that the limit or a stop ended: the session it may have started is ended, unless the act id is one that started earlier (a replay after a restart), which keeps its session.</summary>
    private async ValueTask<Result<StartedSession>> CutShort(string actId)
    {
        if (await book.Find(ActId.From(actId), CancellationToken.None).ConfigureAwait(false) is { } stored)
        {
            return Answer(actId, stored.Pane);
        }

        _ = await host.Stop(new HostRef(host.Kind, "sindri-" + actId), CancellationToken.None).ConfigureAwait(false);
        return SindriErrors.AgentStartFailed.With(gate.Stopping.IsCancellationRequested
            ? "Sindri is stopping, so the session was not started; start it again after the next start"
            : $"the session was not started within {StartLimit.TotalMinutes} min");
    }

    /// <summary>A host failure: a name that already lives is a start that went through earlier (a replay after a restart), so it answers what was stored; any other failure is returned as it is.</summary>
    private async ValueTask<Result<StartedSession>> Replayed(Error error, string actId) =>
        error.Kind == ErrorKind.Conflict && await book.Find(ActId.From(actId), CancellationToken.None).ConfigureAwait(false) is { } stored
            ? Answer(actId, stored.Pane)
            : error.Kind == ErrorKind.Conflict ? SindriErrors.AgentStartFailed.With(error.Message) : error;

    private StartedSession Answer(string actId, TmuxPaneId pane) =>
        new(SessionId.From("sindri-" + actId), ActId.From(actId), "starting",
            callers.Current is { Class: CallerClass.RemoteHuman } ? null : new StartedHost(panes.Socket, "sindri-" + actId, pane.Value));   // why: a phone never gets the tmux socket

    [GeneratedRegex("^[a-z0-9]{8,32}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ActIdShape { get; }
}
