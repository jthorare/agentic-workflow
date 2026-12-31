using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// What bounds one Mate restart and what a paired device is told when it fails (issue 5668). Once the old Mate is being stopped the restart runs to
/// its end, whatever becomes of the request: it ends only when serve stops or after <see cref="Limit"/>. The answer comes at that limit also when the
/// restart is stuck in work that no token ends (issue 7149); that work keeps its turn until it ends, so two starts never overlap.
/// </summary>
/// <param name="gate">Serve's lifetime.</param>
/// <param name="time">The clock of the limit.</param>
/// <param name="log">Where the full reason of a device's failed restart stays.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class RestartMateRun(ICommandGate gate, TimeProvider time, ILogger<RestartMateRun> log)
{
    // why 90 s: a resume that ends at once is followed by a second start (issue 5966), and each stop, start and host read may take seconds
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private const string Failed = "the Mate didn't start; look at the computer";

    /// <summary>Waits for the turn, at most <see cref="Limit"/>.</summary>
    /// <returns>True with the turn; false when the start before this one still holds it.</returns>
    internal async ValueTask<bool> Turn(CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(Limit, time);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            await MateStartGate.One.WaitAsync(waiting.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Runs <paramref name="replace"/>, which stops the old Mate and starts the new one.</summary>
    internal async ValueTask<Result<MateStatus>> ToTheEnd(Func<CancellationToken, ValueTask<Result<MateStatus>>> replace)
    {
        using var limit = new CancellationTokenSource(Limit, time);
        using var running = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, gate.Stopping);
        var token = running.Token;
        try
        {
            return await Task.Run(() => replace(token).AsTask(), CancellationToken.None).WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !gate.Stopping.IsCancellationRequested)
        {
            return SindriErrors.MateStartFailed.With(string.Create(CultureInfo.InvariantCulture, $"the restart took over {Limit.TotalSeconds:0} s"));
        }
    }

    /// <summary>The restart's answer as <paramref name="caller"/> gets it: a paired device learns no path, socket or tmux text.</summary>
    internal Result<MateStatus> For(CallerContext caller, Result<MateStatus> restarted)
    {
        if (caller.RemoteDevice is null)
        {
            return restarted;
        }

        if (!restarted.IsError)
        {
            return restarted.Value.SeenBy(caller);
        }

        LogFailed(log, caller.Actor, restarted.Error.Code, restarted.Error.Message);
        return restarted.Error with { Message = Failed };
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "mate.restart for {Actor} failed: {Code} {Reason}")]
    private static partial void LogFailed(ILogger logger, string actor, string code, string reason);
}
