using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>
/// The setup list and the Linear changes are not re-read with every event (#2775): the setup list after an event that can change it, while Settings is shown,
/// or every five minutes; the Linear changes every minute. Both read again on a new connection, and a setup event heard while the views are behind is read again once they caught up.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SlowFollowTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly Uri _url2 = new("http://127.0.0.1:7411/");
    private readonly FakeSindriApi _api = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private long _sequence = 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ShellViewModel Shell()
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var shell = new ShellViewModel(records, _api, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        shell.Health.Show(_url, A.Status());
        return shell;
    }

    // What the follower does after an event: the event is heard, then one round of re-reads.
    private Task After(ShellViewModel shell, string type)
    {
        shell.Health.Event(new EventView(++_sequence, type, _clock.GetUtcNow()));
        return shell.Health.RefreshViews(_url, Ct);
    }

    [Fact]
    public async Task The_setup_list_is_read_again_after_a_setup_event_after_five_minutes_and_while_Settings_is_shown()
    {
        var shell = Shell();
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(1, _api.SetupCalls);

        foreach (var type in new[] { "fleet.changed", "service.ran", "job.progress", "workflow.node.finished", "board.card.moved" })
        {
            await After(shell, type);
        }

        Assert.Equal(1, _api.SetupCalls);

        await After(shell, "setup.step.changed");
        Assert.Equal(2, _api.SetupCalls);
        await After(shell, "repo.onboarded");
        Assert.Equal(3, _api.SetupCalls);

        _clock.Advance(TimeSpan.FromMinutes(5));
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(4, _api.SetupCalls);

        shell.GoTo(PageId.Settings);   // opening the checklist's page reads it at once
        Assert.Equal(5, _api.SetupCalls);
        await After(shell, "fleet.changed");   // and every event reads it while the page is shown
        Assert.Equal(6, _api.SetupCalls);
    }

    [Fact]
    public async Task A_setup_event_heard_while_the_views_are_behind_is_read_again_once_they_caught_up()
    {
        var shell = Shell();
        await shell.Health.RefreshViews(_url, Ct);
        shell.Health.Show(_url, A.Status() with { Views = new AsOfView(Cursor: 5, LedgerHead: 9, ProjectedAt: null, Rebuilding: false, Stalled: false) });

        await After(shell, "setup.step.changed");
        await shell.Health.RefreshViews(_url, Ct);   // still behind: the list may not show the step yet, so the event stays unread
        Assert.Equal(3, _api.SetupCalls);

        shell.Health.Show(_url, A.Status() with { Views = new AsOfView(Cursor: 9, LedgerHead: 9, ProjectedAt: null, Rebuilding: false, Stalled: false) });
        await shell.Health.RefreshViews(_url, Ct);
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(4, _api.SetupCalls);
    }

    [Fact]
    public async Task The_Linear_changes_are_read_on_connect_then_once_a_minute_and_again_on_a_new_connection()
    {
        var shell = Shell();
        await shell.Health.RefreshViews(_url, Ct);
        _ = Assert.Single(_api.LinearSinceAfters);

        foreach (var type in new[] { "fleet.changed", "service.ran", "setup.step.changed", "context.sources.synced" })
        {
            await After(shell, type);
        }

        _ = Assert.Single(_api.LinearSinceAfters);

        _clock.Advance(TimeSpan.FromSeconds(60));
        await shell.Health.RefreshViews(_url, Ct);
        Assert.Equal(2, _api.LinearSinceAfters.Count);

        await shell.Health.RefreshViews(_url2, Ct);
        Assert.Equal(3, _api.LinearSinceAfters.Count);
    }
}
