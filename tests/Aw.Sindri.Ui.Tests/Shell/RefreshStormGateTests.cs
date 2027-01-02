using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>Verifies #2775 gating, reconnect resets, watermark commit-on-success, and in-flight cancellation for Reviews, Sandbox, and ContextMap.</summary>
[Lane(TestLane.Unit)]
public sealed class RefreshStormGateTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly Uri _url2 = new("http://127.0.0.1:7411/");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (ShellViewModel Shell, FakeSindriApi Api, FakeTimeProvider Clock) CreateShell()
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var api = new FakeSindriApi();
        var clock = new FakeTimeProvider(A.Noon);
        var shell = new ShellViewModel(records, api, clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        shell.Health.Show(_url, A.Status());
        return (shell, api, clock);
    }

    [Fact]
    public async Task Reviews_gate_skips_unrelated_events_on_home_and_refreshes_on_review_event_60s_and_tab()
    {
        var (shell, api, clock) = CreateShell();

        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(1, api.ReviewsCalls);

        // 100 unrelated high-frequency events on Home do not re-fetch Reviews.
        for (var i = 2; i <= 101; i++)
        {
            shell.Health.Event(new EventView(i, i % 2 == 0 ? "fleet.changed" : "service.ran", clock.GetUtcNow()));
            await shell.Health.RefreshViews(_url, Ct);
        }

        Assert.Equal(1, api.ReviewsCalls);

        // A review event triggers an immediate re-read even on Home.
        shell.Health.Event(new EventView(102, "review.posted", clock.GetUtcNow()));
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(2, api.ReviewsCalls);

        // After 60 s, a background refresh catches up the badge once.
        clock.Advance(TimeSpan.FromSeconds(60));
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(3, api.ReviewsCalls);

        // Switching to Reviews triggers catch-up and active-tab RefreshViews reads immediately.
        shell.GoTo(PageId.Reviews);
        await shell.Reviews.CatchUp;
        Assert.Equal(4, api.ReviewsCalls);

        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(5, api.ReviewsCalls);
    }

    [Fact]
    public async Task Reviews_reconnect_to_new_url_resets_gate_and_updates_target_url_for_retry_and_tab()
    {
        var (shell, api, _) = CreateShell();

        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(1, api.ReviewsCalls);
        Assert.Equal(_url, api.ReviewsUrls[^1]);

        // Reconnect on a new port within 60 s while staying on Home resets initialization and updates Reviews._url.
        await shell.Health.RefreshViews(_url2, Ct);
        Assert.Equal(2, api.ReviewsCalls);
        Assert.Equal(_url2, api.ReviewsUrls[^1]);

        // Opening Reviews and clicking Retry both hit the new port, never the old dead port.
        shell.GoTo(PageId.Reviews);
        await shell.Reviews.CatchUp;
        Assert.Equal(3, api.ReviewsCalls);
        Assert.Equal(_url2, api.ReviewsUrls[^1]);

        await shell.Reviews.Retry(Ct);
        Assert.Equal(4, api.ReviewsCalls);
        Assert.Equal(_url2, api.ReviewsUrls[^1]);
    }

    [Fact]
    public async Task Overlapping_reviews_refresh_cancels_superseded_request_without_disposal_error_or_stale_overwrite()
    {
        var (shell, api, _) = CreateShell();
        var gate1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        api.ReviewsGate = gate1;
        api.ReviewsAnswer = RouteAnswer.Api("reviews", "empty");

        // Start a slow background refresh #1 while on Home.
        var first = shell.Reviews.TryRefresh(_url, Ct);
        Assert.Equal(1, api.ReviewsCalls);

        // Switching between non-Reviews tabs (SetShown(false)) must NOT drop the background refresh or dispose its CTS.
        shell.GoTo(PageId.Work);
        Assert.False(first.IsCompleted);

        // Start refresh #2 with fresh data; it cancels #1 cleanly without needing gate1 to be released.
        api.ReviewsGate = null;
        api.ReviewsAnswer = RouteAnswer.Api("reviews", "some");
        var second = shell.Reviews.TryRefresh(_url, Ct);

        _ = await Task.WhenAll(first, second);

        Assert.False(await first);
        Assert.True(await second);
        Assert.Equal(2, api.ReviewsCalls);
        Assert.Equal(string.Empty, shell.Reviews.Error);
        Assert.False(shell.Reviews.IsLoading);
        Assert.Equal(2, shell.Reviews.WaitingCount);

        // Disposing Reviews while a read is in flight cancels cleanly without ObjectDisposedException.
        var gate3 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        api.ReviewsGate = gate3;
        var third = shell.Reviews.TryRefresh(_url, Ct);
        shell.Reviews.Dispose();
        Assert.False(await third);
    }

    [Fact]
    public async Task Sandbox_gate_skips_unrelated_events_fires_once_per_page_switch_and_guards_not_running()
    {
        var (shell, api, clock) = CreateShell();

        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(1, api.SandboxStatusCalls);

        // 100 unrelated SSE events on Home do not re-poll /sindri/sandbox/status.
        for (var i = 2; i <= 101; i++)
        {
            shell.Health.Event(new EventView(i, "item.created", clock.GetUtcNow()));
            await shell.Health.RefreshViews(_url, Ct);
        }

        Assert.Equal(1, api.SandboxStatusCalls);

        // Navigating to System triggers exactly ONE sandbox refresh (not two from IsSystem + IsSettings).
        shell.GoTo(PageId.System);
        Assert.Equal(2, api.SandboxStatusCalls);

        // Navigating to Settings triggers exactly ONE sandbox refresh.
        shell.GoTo(PageId.Settings);
        Assert.Equal(3, api.SandboxStatusCalls);

        // Returning to Home and opening Settings while NotRunning sends zero requests.
        shell.GoTo(PageId.Home);
        _ = shell.Health.NotRunning("stopped");
        shell.GoTo(PageId.Settings);
        Assert.Equal(3, api.SandboxStatusCalls);

        // Reconnecting on a new URL while on Home resets initialization and refreshes once.
        shell.GoTo(PageId.Home);
        shell.Health.Show(_url2, A.Status());
        await shell.Health.RefreshViews(_url2, Ct);
        Assert.Equal(4, api.SandboxStatusCalls);
    }

    [Fact]
    public async Task ContextMap_gate_skips_unrelated_events_and_refreshes_on_matching_events_system_entry_and_reconnect()
    {
        var (shell, api, clock) = CreateShell();

        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(1, api.MapPublishCalls);

        // 100 unrelated SSE events on Home do not re-poll /sindri/context/map/publish.
        for (var i = 2; i <= 101; i++)
        {
            shell.Health.Event(new EventView(i, "fleet.changed", clock.GetUtcNow()));
            await shell.Health.RefreshViews(_url, Ct);
        }

        Assert.Equal(1, api.MapPublishCalls);

        // Matching context.* and map.* events trigger immediate refreshes on Home.
        shell.Health.Event(new EventView(102, "context.map.published", clock.GetUtcNow()));
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(2, api.MapPublishCalls);

        shell.Health.Event(new EventView(103, "map.updated", clock.GetUtcNow()));
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(3, api.MapPublishCalls);

        // Switching to System triggers ReadCards -> immediate MapPublish refresh.
        shell.GoTo(PageId.System);
        Assert.Equal(4, api.MapPublishCalls);

        // Leaving System and reconnecting on a new URL resets initialization and refreshes once.
        shell.GoTo(PageId.Home);
        await shell.Health.RefreshViews(_url2, Ct);
        Assert.Equal(5, api.MapPublishCalls);
    }

    [Theory]
    [InlineData("context.model.called", 1)]
    [InlineData("context.sources.synced", 1)]
    [InlineData("context.map.held", 2)]
    [InlineData("codeindex.built", 2)]
    [InlineData("profile.changed", 2)]
    public async Task The_maps_publish_state_is_read_again_only_after_an_event_that_can_change_it(string type, int reads)   // 1,342 of the first two in 15 h cost most of 806 reads (#5996)
    {
        var (shell, api, clock) = CreateShell();
        await shell.Health.RefreshViews(_url, Ct);

        shell.Health.Event(new EventView(2, type, clock.GetUtcNow()));
        await shell.Health.RefreshViews(_url, Ct);

        Assert.Equal(reads, api.MapPublishCalls);
    }

    [Fact]
    public async Task Failed_initial_reads_do_not_commit_watermarks_and_retry_on_next_tick()
    {
        var (shell, api, _) = CreateShell();
        api.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "views behind");
        api.SandboxStatusAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "views behind");
        api.MapPublishAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "views behind");

        // Initial connect fails transiently for all three views.
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal((1, 1, 1), (api.ReviewsCalls, api.SandboxStatusCalls, api.MapPublishCalls));

        // Next tick with no new events and < 60 s elapsed must retry all three because none succeeded.
        api.ReviewsAnswer = RouteAnswer.Api("reviews", "some");
        api.SandboxStatusAnswer = RouteAnswer.UiScenarios("sandbox-status", "ready");
        api.MapPublishAnswer = RouteAnswer.Api("context-map-publish", "published");
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal((2, 2, 2), (api.ReviewsCalls, api.SandboxStatusCalls, api.MapPublishCalls));

        // Once succeeded, subsequent unrelated ticks on Home are gated.
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal((2, 2, 2), (api.ReviewsCalls, api.SandboxStatusCalls, api.MapPublishCalls));
    }
}
