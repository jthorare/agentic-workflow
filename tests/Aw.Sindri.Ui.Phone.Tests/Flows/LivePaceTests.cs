using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>How often a busy computer makes the phone read: at once for the first event, then at most once a second, and never without the last one.</summary>
[Trait("Lane", "unit")]
public sealed class LivePaceTests
{
    private const string Events = "GET /sindri/events";
    private static readonly TimeSpan _second = TimeSpan.FromSeconds(1);

    [Fact]
    public void The_first_event_is_read_at_once_and_the_next_ones_a_second_apart() => Live([2, 3, 4], reads => reads, async (clock, reads, _) =>
    {
        await Until(() => reads() == 2);
        foreach (var expected in (int[])[3, 4])
        {
            await Until(() => !clock.Pauses.IsEmpty);
            Assert.Equal((_second, expected - 1), (Assert.Single(clock.Pauses), reads()));
            clock.Pauses.Clear();
            clock.Advance(_second);
            await Until(() => reads() == expected);
        }
    });

    [Fact]
    public void Events_that_come_during_the_pause_share_one_last_read() => Live([2, 3, 4, 5, 6, 7], static reads => reads < 3 ? reads : 7, async (clock, reads, events) =>
    {
        await Until(() => !clock.Pauses.IsEmpty);
        Assert.Equal(2, reads());
        clock.Pauses.Clear();
        clock.Advance(_second);
        await Until(() => reads() == 3);
        // why: a read for one of the events that are left would pause first, so the stream is taken to its end or a pause shows
        await Until(() => events.Ends > 0 || !clock.Pauses.IsEmpty);
        clock.Advance(_second * 5);
        await UiQueue.Drain();

        Assert.Equal(3, reads());
        Assert.Empty(clock.Pauses);
    });

    [Fact]
    public void An_event_after_a_quiet_second_is_read_at_once() => UiPump.Run(async () =>
    {
        var clock = new PauseClock();
        var pace = new ReadPace(clock);
        await pace.Wait(TestContext.Current.CancellationToken);
        pace.Mark();
        clock.Advance(_second);

        await pace.Wait(TestContext.Current.CancellationToken);

        Assert.Empty(clock.Pauses);
    });

    // A stream that says these events at once and stays open. What a read holds comes from how many were made.
    private static void Live(long[] events, Func<int, long> holds, Func<PauseClock, Func<int>, EventsTaken, Task> body) => UiPump.Run(async () =>
    {
        using var sindri = new CannedSindri();
        using var taken = new EventsTaken(sindri);
        using var http = new HttpClient(taken);
        _ = sindri.Open.Add(Events);
        sindri.On(Events, string.Concat(events.Select(static e => $"data: {{\"sequence\":{e.ToString(CultureInfo.InvariantCulture)},\"type\":\"x\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}\n\n")));
        var clock = new PauseClock();
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var reads = 0;
        var live = new LiveReads(api, static () => RemoteSindri.Address(5000), clock, () => Task.FromResult(holds(++reads)));

        live.Start();
        await body(clock, () => reads, taken);
        live.Stop();
        await live.Run;
    });

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 2000, "it never came");
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }
}
