using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Server;

/// <summary>
/// The delivery host at serve start (issue 6030): the step that marks a message typed by the last process as uncertain runs before any delivery pass,
/// and again until it worked. Without it a message that was typed and not recorded would be typed a second time.
/// </summary>
public sealed class CardWakeDeliveryHostTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task The_host_runs_the_restart_step_before_any_pass_and_again_until_it_worked()
    {
        var delivery = new Recorded { StartsThatFail = 1 };
        var held = new HeldLease();
        var clock = new SteppedClock(new FakeTimeProvider());
        await using var services = new ServiceCollection().AddSingleton<ICardWakeDelivery>(delivery).BuildServiceProvider();
        using var host = new CardWakeDeliveryHost(services.GetRequiredService<IServiceScopeFactory>(), held, clock, NullLogger<CardWakeDeliveryHost>.Instance);

        await host.StartAsync(Token);
        try
        {
            await clock.Armed();
            Assert.Empty(delivery.Calls);

            held.Hold(new LeaseGrant(FakeProcessProbe.Holder(100), 1, clock.GetUtcNow().AddMinutes(1)));
            for (var pass = 0; pass < 4; pass++)
            {
                await clock.Step(TimeSpan.FromSeconds(2));
                await clock.Armed();
            }

            Assert.Equal(["start", "start", "pass", "pass"], delivery.Calls);
        }
        finally
        {
            await host.StopAsync(Token);
        }
    }

    private sealed class Recorded : ICardWakeDelivery
    {
        private readonly Lock _gate = new();
        private readonly List<string> _calls = [];

        public int StartsThatFail { get; set; }

        public IReadOnlyList<string> Calls
        {
            get
            {
                lock (_gate)
                {
                    return [.. _calls];
                }
            }
        }

        public ValueTask<Result<Unit>> Start(CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _calls.Add("start");
                return ValueTask.FromResult<Result<Unit>>(StartsThatFail-- > 0 ? SindriErrors.ViewsStalled.With("The ledger is busy") : Unit.Value);
            }
        }

        public ValueTask<Result<Unit>> Pass(CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _calls.Add("pass");
                return ValueTask.FromResult<Result<Unit>>(Unit.Value);
            }
        }
    }
}
