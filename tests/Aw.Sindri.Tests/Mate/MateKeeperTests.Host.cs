using Aw.Sindri.Core.Lease;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mate;

public sealed partial class MateKeeperTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task The_host_waits_for_the_lease_even_with_a_snapshot_then_recovers_once()
    {
        _records.Record = Ran();
        CollectorSees(Seen, Path.Combine(_home, "mate"));
        var held = new HeldLease();
        var clock = new SteppedClock(new FakeTimeProvider());
        await using var services = new ServiceCollection().AddSingleton(Keeper()).BuildServiceProvider();
        using var service = new MateHost(services.GetRequiredService<IServiceScopeFactory>(), held, _snapshot, _starts, clock, NullLogger<MateHost>.Instance);

        await service.StartAsync(Token);
        try
        {
            await clock.Armed();
            Assert.Empty(_host.Started);

            held.Hold(new LeaseGrant(FakeProcessProbe.Holder(100), 1, clock.GetUtcNow().AddMinutes(1)));
            await clock.Step(TimeSpan.FromSeconds(1));
            await clock.Armed();
            Assert.Contains(Seen, Assert.Single(_host.Started).Argv, StringComparer.Ordinal);

            for (var waited = 0; waited < 30; waited += 3)   // the host counts the 30 s in steps of 3
            {
                await clock.Step(TimeSpan.FromSeconds(3));
                await clock.Armed();
            }

            _ = Assert.Single(_host.Started);
        }
        finally
        {
            await service.StopAsync(Token);
        }
    }
}
