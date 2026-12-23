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
