using System.Collections.Concurrent;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class LiveReadsTests
{
    private static string Event(long sequence) => $"data: {{\"sequence\":{sequence.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"type\":\"x\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}\n\n";

    [Fact]
    public async Task A_newer_event_reads_everything_again_and_one_already_shown_does_not()
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        sindri.On("GET /sindri/events", Event(3) + Event(8) + Event(8));
        var reads = 0;
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var live = new LiveReads(api, static () => RemoteSindri.Address(5000), clock, () => Task.FromResult((long)(++reads == 1 ? 5 : 8)));

        live.Start();
        while (reads < 2)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        live.Stop();
        await live.Run;

        Assert.Equal(2, reads);
    }

    /// <summary>The computer ends the stream of a phone it has just removed: the next read says so, and nobody should wait seconds for it.</summary>
    [Theory]
    [InlineData(60, 200)]
    [InlineData(5, 200)]
    [InlineData(0, 5000)]
    [InlineData(4, 5000)]
    public void A_stream_that_ends_is_followed_by_a_read_at_once_unless_it_ended_as_soon_as_it_began(int lived, int pause) => UiPump.Run(async () =>
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        sindri.On("GET /sindri/events", string.Empty);
        var stream = sindri.Hold("GET /sindri/events");
        var read = 0;
        var clock = new PauseClock();
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var live = new LiveReads(api, static () => RemoteSindri.Address(5000), clock, () => Task.FromResult((long)++read));

        live.Start();
        await Until(() => sindri.Calls.Contains("GET /sindri/events", StringComparer.Ordinal));
        clock.Advance(TimeSpan.FromSeconds(lived));
        clock.Pauses.Clear();
        stream.SetResult();
        await Until(() => !clock.Pauses.IsEmpty);

        Assert.Equal(TimeSpan.FromMilliseconds(pause), Assert.Single(clock.Pauses));
        Assert.Equal(1, read);

        clock.Advance(TimeSpan.FromMilliseconds(pause));
        await Until(() => read == 2);
        live.Stop();
        await live.Run;
    });

    // Waits for the thing itself, not for a fixed time: a busy computer takes longer than any guess.
    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 2000, "it never came");
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Records how long each pause is when the code begins it.</summary>
    private sealed class PauseClock() : FakeTimeProvider(KnownInstants.Epoch)
    {
        internal ConcurrentQueue<TimeSpan> Pauses { get; } = new();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            Pauses.Enqueue(dueTime);
            return timer;
        }
    }
}
