using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Commands;

/// <summary>
/// The chain's outermost decorator (API spec §2.1): links every command to shutdown and serializes process-wide writes.
/// A command that waits longer than 5 s fails with SND-API-009 and never reaches the audit, so it writes nothing.
/// A command that held the gate longer than that is named in the log when it leaves (issue 5975).
/// </summary>
/// <param name="inner">The rest of the chain.</param>
/// <param name="gate">The process-wide gate.</param>
/// <param name="clock">The clock the 5 s limit runs on.</param>
/// <param name="perLaunch">Whether the handler serializes writes per launch instead of process-wide.</param>
/// <param name="logger">Gets the line for a hold over 5 s; null in a composition without logging.</param>
/// <typeparam name="TRequest">The command record.</typeparam>
/// <typeparam name="TResponse">What it answers.</typeparam>
internal sealed class CommandGate<TRequest, TResponse>(IService<TRequest, TResponse> inner, CommandGateLock gate, TimeProvider clock, bool perLaunch = false, ILogger? logger = null)
    : Decorated<TRequest, TResponse>(inner)
    where TRequest : notnull
{
    /// <summary>The service it wraps (for the chain-order test).</summary>
    internal IService<TRequest, TResponse> Next => Inner;

    public override async ValueTask<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken)
    {
        using var running = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, gate.Stopping);   // a stop cancels the holder

        // Session reports serialize with closure per launch. Waiting for worktree creation here can
        // expire live sessions. Keep the same shutdown, audit, authorization and validation chain.
        var entered = false;
        var since = 0L;
        try
        {
            if (!perLaunch)
            {
                var waiting = clock.GetTimestamp();
                entered = await gate.Enter(clock, running.Token).ConfigureAwait(false);
                CommandTelemetry.GateWait.Record(clock.GetElapsedTime(waiting).TotalSeconds);
                if (!entered)
                {
                    return SindriErrors.CommandBusy.With("another command held the command gate for 5 s; try again in a moment");
                }

                since = clock.GetTimestamp();
            }

            running.Token.ThrowIfCancellationRequested();
            return await Inner.Handle(request, running.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (gate.Stopping.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return Stopping();
        }
        finally
        {
            if (entered)
            {
                gate.Exit();
                GateHolds.Report(logger, typeof(TRequest).Name, clock.GetElapsedTime(since));
            }
        }
    }

    // The process stopped while the command waited or ran: a refusal like a busy gate, not a handler failure.
    private static Error Stopping() => SindriErrors.CommandBusy.With("the process is stopping, so the command was cancelled; run it again after the next start");
}
