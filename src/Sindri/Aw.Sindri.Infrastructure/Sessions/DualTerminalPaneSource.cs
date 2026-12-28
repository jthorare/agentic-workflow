using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Dual-source <see cref="ITerminalPaneSource"/> (boards spec PR 12): routes tmux-backed sessions to <see cref="TmuxTerminalPaneSource"/>
/// and Rex-only sessions (<see cref="TerminalTarget.IsRex"/>) to <see cref="RexTerminalPaneSource"/>.
/// </summary>
internal sealed class DualTerminalPaneSource(ITerminalPaneLocator locator, TmuxTerminalPaneSource tmux, RexTerminalPaneSource rex) : ITerminalPaneSource
{
    /// <inheritdoc/>
    public async ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, CancellationToken cancellationToken)
    {
        var found = await locator.Find(session, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value.IsRex)
        {
            var rexRef = new SessionRef(session.Provider, SessionId.From(found.Value.Pane));
            return await rex.Open(rexRef, size, found.Value.StartedBySindri, cancellationToken).ConfigureAwait(false);
        }

        return await tmux.Open(session, size, cancellationToken).ConfigureAwait(false);
    }
}
