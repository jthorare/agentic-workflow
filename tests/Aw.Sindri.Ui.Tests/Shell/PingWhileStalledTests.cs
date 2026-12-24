using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>
/// The follow's ping and the views (#5259): while the last status said the projector is stalled, a ping also asks for a re-read, because the
/// projector's own retry sends no event when it works. With a healthy status a ping reads nothing more than itself.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class PingWhileStalledTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task Settled(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    // The app followed, on Home, with Work on the Linear view read once.
    private async Task<ShellViewModel> Followed()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Settled(() => shell.State == ShellState.Normal);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Settled(() => shell.Linear.Mine.Rows.Count > 0);
        await shell.Linear.Reading;
        return shell;
    }

    [Fact]
    public Task With_a_healthy_status_one_ping_reads_no_status_and_no_list() => UiThread.Run(async () =>
    {
        _ = await Followed();
        var (pings, statuses, lists) = (_server.PingCalls, _server.StatusCalls, _server.LinearQueries.Count);

        _clock.Advance(HealthViewModel.PingEvery);
        await Settled(() => _server.PingCalls > pings);
        await Task.Delay(50, Token);   // a re-read the ping asked for would have started by now

        Assert.Equal((statuses, lists), (_server.StatusCalls, _server.LinearQueries.Count));
    }, Token);

    // Home, the page shown, carries the stalled banner from the status; no event follows the projector's recovery.
    [Fact]
    public Task When_the_projector_recovers_with_no_event_one_ping_takes_the_stalled_banner_away() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Views = new AsOfView(Cursor: 7, LedgerHead: 8, ProjectedAt: A.Noon, Rebuilding: false, Stalled: true) };
        _server.ServiceView = RouteAnswer.SpecShaped("services", "stalled");
        var shell = await Followed();
        await Settled(() => shell.Health.Banner.IsStalled);
        (_server.Current, _server.ServiceView) = (A.Status(), RouteAnswer.SpecShaped("services", "fixture"));

        _clock.Advance(HealthViewModel.PingEvery);

        await Settled(() => !shell.Health.Banner.IsStalled);
    }, Token);
}
