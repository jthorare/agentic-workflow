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
}
