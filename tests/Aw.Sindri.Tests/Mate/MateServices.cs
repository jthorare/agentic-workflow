using Aw.Kernel;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The Mate's restart as the tests build it, for the computer's owner and with no wait after a resume.</summary>
internal static class MateServices
{
    internal static RestartMateService Restart(MateSeat seat, IMateForwarder forwarder, IMateStarter starter, IMateRecordStore records) =>
        new(
            new MateRunner(seat, forwarder, starter, records, TimeProvider.System, new MateStarts()) { Settle = TimeSpan.Zero },
            seat,
            forwarder,
            new FixedCallerContextAccessor(A.Caller().Human().Build()),
            new RestartMateRun(new MateSessionTests.NeverStops(), TimeProvider.System, NullLogger<RestartMateRun>.Instance));
}

/// <summary>A Rex that places no Mate block and answers the presence question as given; null is a Rex that doesn't answer in time.</summary>
internal sealed class QuietRex(bool? presence) : IMateRexHost
{
    public int Stops { get; private set; }

    public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult<MateRexBlock?>(null);

    public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult(presence);

    public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<MateRexBlock?>>((MateRexBlock?)null);

    public ValueTask Stop(CancellationToken cancellationToken)
    {
        Stops++;
        return ValueTask.CompletedTask;
    }
}
