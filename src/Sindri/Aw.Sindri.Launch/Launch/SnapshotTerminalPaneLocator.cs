using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Finds the pane of a session from the collector's last pass (agents spec §15.2). A 'sindri-&lt;actId&gt;' name is a one-off session and a 'snd-&lt;launchId&gt;' name is a
/// launched workflow session, 'snd-mate' is the Centralized Mate (Boards PR 8), both on this home's launch socket (the session name stands for its one pane until the agent's fleet file joins it by session name plus pane id). Any other id
/// is a discovered session: its tmux facts give the socket path and the pane id; no tmux facts is SND-AGENT-015 with the host kind, no such session is 016.
/// </summary>
internal sealed partial class SnapshotTerminalPaneLocator(ISessionSnapshot snapshot, TmuxHostOptions options, Core.Mate.IMateRexHost? mateRex = null) : ITerminalPaneLocator
{
    /// <inheritdoc/>
    public async ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken)
    {
        var id = session.Id.Value;
        if (string.Equals(id, Core.Mate.MateSession.Name, StringComparison.Ordinal) && mateRex is not null)
        {
            if (await mateRex.Find(cancellationToken).ConfigureAwait(false) is { } rexBlock)
            {
                return new TerminalTarget("rex", SocketIsPath: false, rexBlock.Block, rexBlock.Block, Foreign: false) { IsRex = true };
            }
        }

        if (IsOwnedLaunchSession(id))
        {
            return new TerminalTarget(options.Socket, SocketIsPath: false, id, id, Foreign: false);
        }

        if (snapshot.Current is not { } pass)
        {
            return SindriErrors.AgentPaneUnknown.With("no scan of the sessions has finished yet");
        }

        if (SessionRows.Find(pass, session) is not { } found)
        {
            return Missing(pass);
        }

        var discovered = Discovered(found);
        // why: it runs in tmux, so a missing pane is one the scan did not read; "no pane" is final for the client, so it isn't said (#6261)
        if (discovered.IsError && string.Equals(found.Host.Kind, "tmux", StringComparison.Ordinal))
        {
            return SindriErrors.AgentPaneUnknown.With("the last scan did not read the tmux pane");
        }

        return discovered.IsSuccess ? await MatesOwn(discovered.Value, cancellationToken).ConfigureAwait(false) : discovered;
    }

    private static Error Missing(SessionSnapshot pass) =>
        CouldNotLook(pass)
            ? SindriErrors.AgentPaneUnknown.With("the last scan could not look at every session")
            : SindriErrors.AgentPaneGone.With("no live session has that ref");

    // why: a pass that could not read tmux, its socket (unix-sockets, open-files) or the processes, or had no collector at all, lists too few sessions, so a missing one is not proven gone (#6261)
    private static bool CouldNotLook(SessionSnapshot pass) =>
        pass.Problems.Any(static p => !p.HidesNoSession && (string.Equals(p.Code, SindriErrors.SessionsUnavailable.Code, StringComparison.Ordinal)
            || string.Equals(p.Source, "tmux", StringComparison.Ordinal) || string.Equals(p.Source, "processes", StringComparison.Ordinal) || IsSocketRead(p.Source)));

    private static bool IsSocketRead(string source) => string.Equals(source, "unix-sockets", StringComparison.Ordinal) || string.Equals(source, "open-files", StringComparison.Ordinal);

    // The Mate's Rex block is also listed under its agent's own session ref, which carries no launch id: one block, one answer.
    private async ValueTask<TerminalTarget> MatesOwn(TerminalTarget target, CancellationToken cancellationToken) =>
        target is { IsRex: true, StartedBySindri: false } && mateRex is not null && await mateRex.Find(cancellationToken).ConfigureAwait(false) is { } mate
            && string.Equals(mate.Block, target.Pane, StringComparison.Ordinal)
            ? new TerminalTarget(target.Socket, target.SocketIsPath, target.Session, target.Pane, target.Foreign) { IsRex = true, StartedBySindri = true }
            : target;

    // A session this Sindri did not start: its tmux facts, else its Rex block, else it has no pane.
    private Result<TerminalTarget> Discovered(ObservedSession found)
    {
        if (found.Host.Tmux is not { Socket: { Length: > 0 } socket, Session: { Length: > 0 } name, Pane: { Length: > 0 } pane })
        {
            if (found.Host.RexBlock is { Length: > 0 } block && RexBlockId.IsValid(block))
            {
                return new TerminalTarget("rex", SocketIsPath: false, block, block, Foreign: true) { IsRex = true, StartedBySindri = found.LaunchId is not null };
            }

            return SindriErrors.AgentNoPane.With($"the session runs in {found.Host.Label} ({found.Host.Kind}), not in a tmux pane");
        }

        var own = string.Equals(found.Host.Tmux.SocketKind, "sindri", StringComparison.Ordinal) && !IsAnotherHomesLauncher(socket);
        return new TerminalTarget(socket, SocketIsPath: true, name, pane, Foreign: !own) { ServerPid = found.Host.Tmux.ServerPid };
    }

    // Another home's launcher socket has the kind 'sindri' too, and its sessions are not this Sindri's to resize or end (issue 5792).
    private bool IsAnotherHomesLauncher(string socket)
    {
        var file = socket[(socket.LastIndexOf('/') + 1)..];
        return file.StartsWith(TmuxHostOptions.DefaultSocket, StringComparison.Ordinal) && !string.Equals(file, options.Socket, StringComparison.Ordinal);
    }

    private static bool IsOwnedLaunchSession(string id) =>
        OneOff.IsMatch(id)
        || string.Equals(id, Core.Mate.MateSession.Name, StringComparison.Ordinal)
        || (id.StartsWith("snd-", StringComparison.Ordinal) && LaunchId.TryFrom(id["snd-".Length..], out _));

    [GeneratedRegex(@"\Asindri-[a-z0-9]{8,32}\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OneOff { get; }
}
