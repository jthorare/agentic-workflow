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
    [InlineData(60, 1, 2)]
    [InlineData(0, 1, 1)]
    [InlineData(0, 6, 2)]
    public void A_stream_that_ends_is_followed_by_a_read_at_once_unless_it_ended_as_soon_as_it_began(int lived, int waited, int reads) => UiPump.Run(async () =>
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        sindri.On("GET /sindri/events", string.Empty);
        var stream = sindri.Hold("GET /sindri/events");
        var read = 0;
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var live = new LiveReads(api, static () => RemoteSindri.Address(5000), clock, () => Task.FromResult((long)++read));

        live.Start();
        await Settle();
        clock.Advance(TimeSpan.FromSeconds(lived));
        stream.SetResult();
        await Settle();
        clock.Advance(TimeSpan.FromSeconds(waited));
        await Settle();
        live.Stop();
        await live.Run;

        Assert.Equal(reads, read);
    });

    private static Task Settle() => Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken);
}
