using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>Verifies #2775 gating: unrelated SSE events on Home do not re-fetch Reviews, Sandbox, or ContextMap.</summary>
[Lane(TestLane.Unit)]
public sealed class RefreshStormGateTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    [Fact]
    public async Task Unrelated_events_on_home_do_not_refetch_reviews_while_review_events_and_60s_ticks_do()
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var api = new FakeSindriApi();
        var clock = new FakeTimeProvider(A.Noon);
        var shell = new ShellViewModel(records, api, clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        var ct = TestContext.Current.CancellationToken;

        // Initial connect reads Reviews once for the tab badge.
        await shell.Health.RefreshViews(_url, ct);
        Assert.Equal(1, api.ReviewsCalls);

        // Unrelated high-frequency events (fleet.changed, job.progress, service.ran) do not trigger Reviews reads while on Home.
        shell.Health.Event(new EventView(2, "fleet.changed", clock.GetUtcNow()));
        shell.Health.Event(new EventView(3, "job.progress", clock.GetUtcNow()));
        shell.Health.Event(new EventView(4, "service.ran", clock.GetUtcNow()));
        await shell.Health.RefreshViews(_url, ct);
        Assert.Equal(1, api.ReviewsCalls);

        // A review event triggers an immediate re-read even on Home.
        shell.Health.Event(new EventView(5, "review.posted", clock.GetUtcNow()));
        await shell.Health.RefreshViews(_url, ct);
        Assert.Equal(2, api.ReviewsCalls);

        // After 60 s, a background refresh catches up the badge once.
        clock.Advance(TimeSpan.FromSeconds(60));
        await shell.Health.RefreshViews(_url, ct);
        Assert.Equal(3, api.ReviewsCalls);

        // Switching to Reviews triggers a refresh when active.
        shell.GoTo(PageId.Reviews);
        await shell.Health.RefreshViews(_url, ct);
        Assert.True(api.ReviewsCalls >= 4);
    }
}
