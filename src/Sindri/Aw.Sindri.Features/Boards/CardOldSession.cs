using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using SessionId = Aw.Sindri.Core.Ids.SessionId;
using SessionRef = Aw.Sindri.Core.Sessions.SessionRef;
using TerminalInputTimes = Aw.Sindri.Core.Sessions.TerminalInputTimes;

namespace Aw.Sindri.Features.Boards;

/// <summary>The session of an ended conversation, which may still run: an idle end records the end and stops nothing.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardOldSession(ILaunchStop launcher, ISessionHost host, CardAgentProof proof, TerminalInputTimes? terminals = null)
{
    /// <summary>Whether an ended agent is really gone.</summary>
    internal CardAgentProof Proof { get; } = proof;

    /// <summary>
    /// Stops the old session of a conversation that Sindri ended as idle, so no second agent starts beside it. SND-WAKE-001 when a terminal has
    /// it open, or when the stop fails. One that ended by exit or by a limit has none.
    /// </summary>
    internal async ValueTask<Result<Unit>> End(LaunchRow last, CancellationToken cancellationToken)
    {
        if (last.Ended is not { Reason: SessionEndReason.Idle })
        {
            return Unit.Value;
        }

        // why: stopping it would close the terminal under the person who looks at it or types in it
        var session = new HostRef(HostKind.Tmux, LaunchSessionName.For(last.Id));
        var shown = last.ResumableId is { } conversation && terminals is not null && (terminals.Watched(new SessionRef(last.Target, conversation)) || terminals.Watched(new SessionRef(last.Target, SessionId.From(LaunchSessionName.For(last.Id)))));
        if (shown || await host.AttachedClients(session, cancellationToken).ConfigureAwait(false) > 0)
        {
            return SindriErrors.WakeAgentUnreachable.With("The old session of the card's agent is open in a terminal, so nothing starts beside it. Your message is kept (fix: write in that terminal, or close it and send again)");
        }

        var stopped = await launcher.Stop(last.Id, cancellationToken).ConfigureAwait(false);
        return stopped.IsError
            ? SindriErrors.WakeAgentUnreachable.With($"The old session of the card's agent didn't stop, so nothing starts beside it. Your message is kept: {stopped.Error.Message}")
            : Unit.Value;
    }
}
