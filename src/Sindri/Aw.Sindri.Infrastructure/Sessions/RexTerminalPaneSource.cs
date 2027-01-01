using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The Rex <see cref="ITerminalPaneSource"/> (boards spec PR 4, F6): shows one Rex block and types into it (<see cref="RexBlockStream"/>), over a kept connection to Rex's control socket
/// when Rex names one that answers, else with the `rex` CLI (<see cref="RexArgv"/>). The session's id is the Rex block id. Before it attaches it reads the block with `rex block inspect`
/// (<see cref="RexBlockFacts"/>): only a live agent block takes keys; any other block opens as a read-only preview (<see cref="IOpenTerminalPane.ReadOnly"/>), and the view offers Open in Rex.
/// It never starts a Rex server and logs no frame or key.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="RexCli.SystemFolders"/> (a test passes none).</param>
/// <param name="clock">The clock the waits between captures run on; null: the system's.</param>
internal sealed class RexTerminalPaneSource(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null, TimeProvider? clock = null) : ITerminalPaneSource
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <inheritdoc/>
    public ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, CancellationToken cancellationToken) =>
        Open(session, size, startedBySindri: false, cancellationToken);

    /// <summary>Opens a block whose session the pane locator knows the start of; a bare block id says nothing about who started it.</summary>
    public async ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, bool startedBySindri, CancellationToken cancellationToken)
    {
        var block = session.Id.Value;
        if (!RexBlockId.IsValid(block))
        {
            return SindriErrors.AgentNoPane.With("the id is not a Rex block id");
        }

        if (_cli.Locate() is not { } rex)
        {
            return SindriErrors.AgentNoPane.With("rex is not installed (fix: install the Rex app and its CLI)");
        }

        // The runner is synchronous: its calls leave the caller's thread.
        var (answers, facts) = await Task.Run(() => _cli.Answers(rex, cancellationToken) ? (true, _cli.Inspect(rex, block, cancellationToken)) : (false, null), cancellationToken).ConfigureAwait(false);
        if (facts is null)
        {
            return answers ? SindriErrors.AgentPaneGone.With("Rex does not know that block") : SindriErrors.AgentPaneUnknown.With("Rex did not answer");
        }

#pragma warning disable CA2000 // the open pane owns the connection and disposes it
        var control = await Connect(rex, facts.Session, block, cancellationToken).ConfigureAwait(false);
#pragma warning restore CA2000
        return new RexBlockStream(_cli, rex, block, facts, control, size ?? new HostSize(120, 40), _clock) { StartedBySindri = startedBySindri };
    }

    private async Task<RexBlockControl?> Connect(RexBinary rex, string session, string block, CancellationToken cancellationToken) =>
        await Task.Run(() => _cli.ControlSocket(rex, cancellationToken), cancellationToken).ConfigureAwait(false) is { } path
        && await RexControl.Connect(path, session, _clock, cancellationToken).ConfigureAwait(false) is { } control
            ? new RexBlockControl(control, session, block)
            : null;
}
