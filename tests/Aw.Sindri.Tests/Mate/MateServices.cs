using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The Mate's restart as the tests build it, for the computer's owner and with no wait after a resume.</summary>
internal static class MateServices
{
    /// <summary>A computer where no agent of the order can start, so a new Mate starts on the profile's agent and its default model.</summary>
    internal static MateAgents NoAgents(TimeProvider? clock = null) =>
        new(new FixedAgentCatalog(), new FakeStartChecks { Installed = false }, new FakeModelCatalog(), new InMemoryProfiles(), new MateUsage([], clock ?? TimeProvider.System), clock ?? TimeProvider.System);

    /// <summary>A switcher that finds no limit.</summary>
    internal static MateSwitcher Switcher(MateRunner runner, IMateRecordStore records, MateStarts starts) => new(
        runner, NoAgents(), new MateHandoff(new FakeMateTranscript(), new InMemoryMateReceiptStore()), new FakeMateLimits(), records, starts);

    internal static RestartMateService Restart(MateSeat seat, IMateForwarder forwarder, IMateStarter starter, IMateRecordStore records) =>
        new(
            new MateRunner(seat, forwarder, starter, records, new MateStarts(), NoAgents()) { Settle = TimeSpan.Zero },
            seat,
            forwarder,
            new FixedCallerContextAccessor(A.Caller().Human().Build()),
            new RestartMateRun(new MateSessionTests.NeverStops(), TimeProvider.System, NullLogger<RestartMateRun>.Instance));
}
