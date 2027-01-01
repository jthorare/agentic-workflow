using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Timers;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// The live 'command_gate' port with a receipt around it (issue 5555): 'started' is written before the process starts, how it ended after.
/// A node run that already has a receipt runs nothing. A test run never reaches it (<see cref="GraphFence.CommandGate"/> wraps it).
/// </summary>
internal sealed class ReceiptedCommandGate(ICommandGatePort live, ICommandReceipts? receipts, IRedactor? redactor = null) : ICommandGatePort
{
    public async ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (receipts is null || CommandReceiptScope.Current is not { } at)
        {
            return await live.Run(ask, cancellationToken).ConfigureAwait(false);
        }

        var scrubbed = (redactor ?? Redactor.Default).Scrub(string.Join(' ', ask.Command));
        var shown = scrubbed.IsBlocked ? StoredJson.BlockedMarker : scrubbed.Text;
        var step = new CommandStep(at.Run, at.Node, at.ItemIndex);
        var begun = await receipts.Begin(step, shown, ask.Cwd, cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        if (!begun.Value)
        {
            return SindriErrors.GraphBlockFailed.With("this node run already has a command receipt; a command is never run twice");
        }

        var finished = false;
        try
        {
            var run = await live.Run(ask, cancellationToken).ConfigureAwait(false);
            var (status, exit) = Ending(run);
            _ = await receipts.Finish(step, status, exit, CancellationToken.None).ConfigureAwait(false);   // why: a receipt left 'started' reads as interrupted, never as done
            finished = true;
            return run;
        }
        finally
        {
            if (!finished)
            {
                _ = await receipts.Interrupt(step, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static (string Status, int? Exit) Ending(Result<CommandGateRun> run)
    {
        if (run.IsError)
        {
            return ("failed", null);
        }

        if (run.Value.TimedOut)
        {
            return ("timed_out", run.Value.ExitCode);
        }

        return (run.Value.ExitCode == 0 ? "succeeded" : "failed", run.Value.ExitCode);
    }
}
