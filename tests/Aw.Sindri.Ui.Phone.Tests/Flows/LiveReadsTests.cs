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

    [Fact]
    public void A_first_read_that_fails_is_made_again_waiting_longer_each_time_until_one_works() => UiPump.Run(async () =>
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        sindri.On("GET /sindri/events", string.Empty);
        _ = sindri.Hold("GET /sindri/events");
        var clock = new PauseClock();
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var works = false;
        var live = new LiveReads(api, static () => RemoteSindri.Address(5000), clock, () => Task.FromResult(works ? 1 : LiveReads.NotRead));

        live.Start();
        foreach (var pause in (int[])[200, 400, 800, 1600, 3200, 5000, 5000])
        {
            await Until(() => !clock.Pauses.IsEmpty);
            Assert.Equal(TimeSpan.FromMilliseconds(pause), Assert.Single(clock.Pauses));
            Assert.Empty(sindri.Calls);
            works = clock.GetUtcNow() - KnownInstants.Epoch > TimeSpan.FromSeconds(11);
            clock.Pauses.Clear();
            clock.Advance(TimeSpan.FromMilliseconds(pause));
        }

        await Until(() => sindri.Calls.Count == 1);
        live.Stop();
        await live.Run;
    });

    /// <summary>
    /// The computer ends the stream of a phone it has just removed, and the next read says so: nobody should wait seconds for it, however young the stream was.
    /// Streams that keep ending early wait longer each time, so nothing spins.
    /// </summary>
    [Fact]
    public void The_pause_before_listening_again_grows_while_streams_end_early_and_starts_over_after_one_that_held() => UiPump.Run(async () =>
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        sindri.On("GET /sindri/events", string.Empty);
        var stream = sindri.Hold("GET /sindri/events");
        var clock = new PauseClock();
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var read = 0;
        var live = new LiveReads(api, static () => RemoteSindri.Address(5000), clock, () => Task.FromResult((long)++read));

        live.Start();
        var streams = 0;
        foreach (var (lived, pause) in ((int, int)[])[(0, 200), (0, 400), (4, 800), (0, 1600), (0, 3200), (0, 5000), (0, 5000), (5, 200), (0, 400), (60, 200)])
        {
            streams++;
            await Until(() => sindri.Calls.Count == streams);
            clock.Advance(TimeSpan.FromSeconds(lived));
            clock.Pauses.Clear();
            var ended = stream;
            stream = sindri.Hold("GET /sindri/events");
            ended.SetResult();
            await Until(() => !clock.Pauses.IsEmpty);

            Assert.Equal((streams, TimeSpan.FromMilliseconds(pause)), (read, Assert.Single(clock.Pauses)));
            clock.Advance(TimeSpan.FromMilliseconds(pause));
        }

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
}
