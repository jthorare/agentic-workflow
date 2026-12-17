using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Todo;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// The Linear view after the views recover (#5259), through the control plane follow: a list read refused while the projector is stalled is read again
/// when the next event comes (a rebuild records 'views.rebuilt'), with the picked filters and with no Retry click.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ShellLinearRecoveryTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer Rows(LinearIssueQuery query) =>
        string.Equals(query.Group, "teams", StringComparison.Ordinal) ? RouteAnswer.Api("linear-issues", "teams-page2") : RouteAnswer.Api("linear-issues", "mine");

    // The follow re-reads at most once per RefreshEvery on the fake clock: each look moves it on, so a pending re-read runs.
    private async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            _clock.Advance(HealthViewModel.RefreshEvery);
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    // Waits without moving the clock.
    private static async Task Settled(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    // Work on the Linear view with rows shown and the ENG team picked.
    private async Task<ShellViewModel> ShownWithTeamPicked()
    {
        _server.LinearIssuesFor = Rows;
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(() => shell.Linear.Mine.Rows.Count > 0);
        shell.Linear.Filter("team").Pick("ENG");
        await shell.Linear.Reading;
        return shell;
    }

    [Fact]
    public Task After_the_projector_recovers_by_itself_one_ping_reads_the_list_again_with_the_same_filters_and_no_event() => UiThread.Run(async () =>
    {
        var shell = await ShownWithTeamPicked();
        _server.Current = A.Status() with { Views = new AsOfView(Cursor: 7, LedgerHead: 8, ProjectedAt: A.Noon, Rebuilding: false, Stalled: true) };
        _server.LinearIssuesFor = _ => RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 8");
        _server.Push(A.Event(8));
        await Until(() => shell.Linear.ReadProblem == LinearReadProblem.ViewsStalled);

        // the projector's own retry works: the status and the list answer again, and no event says so
        _server.Current = A.Status() with { Views = new AsOfView(Cursor: 8, LedgerHead: 8, ProjectedAt: A.Noon, Rebuilding: false, Stalled: false) };
        _server.LinearIssuesFor = Rows;
        _clock.Advance(HealthViewModel.PingEvery);
        await Settled(() => shell.Linear.ReadProblem == LinearReadProblem.None);

        Assert.Equal((false, "ENG", "ENG"), (shell.Linear.ShowsReadProblem, shell.Linear.Filter("team").Value, LastWorkQuery().Team));
    }, Token);

    // The Work page's own list reads: Home's From elsewhere line reads the assigned count with its own limit.
    private LinearIssueQuery LastWorkQuery() => _server.LinearQueries.Last(q => q.Limit != FromElsewhereViewModel.LinearLimit);

    [Fact]
    public Task After_the_views_recover_the_next_event_reads_the_list_again_with_the_same_filters_and_no_Retry_click() => UiThread.Run(async () =>
    {
        _server.LinearIssuesFor = Rows;
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(() => shell.Linear.Mine.Rows.Count > 0);
        shell.Linear.Filter("team").Pick("ENG");
        await shell.Linear.Reading;

        // the projector stalls: the status says so and the list read is refused
        _server.Current = A.Status() with { Views = new AsOfView(Cursor: 7, LedgerHead: 8, ProjectedAt: A.Noon, Rebuilding: false, Stalled: true) };
        _server.LinearIssuesFor = _ => RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 8");
        _server.Push(A.Event(8));
        await Until(() => shell.Linear.ReadProblem == LinearReadProblem.ViewsStalled);
        var stalled = (shell.Linear.ShowsReadProblem, shell.Linear.Mine.Rows.Count > 0);

        // a rebuild records 'views.rebuilt' and the views catch up: no click on Retry
        _server.Current = A.Status() with { Views = new AsOfView(Cursor: 9, LedgerHead: 9, ProjectedAt: A.Noon, Rebuilding: false, Stalled: false) };
        _server.LinearIssuesFor = Rows;
        _server.Push(A.Event(9, "views.rebuilt"));
        await Until(() => shell.Linear.ReadProblem == LinearReadProblem.None);

        Assert.Equal((true, true), stalled);
        Assert.Equal((false, "ENG", "ENG"), (shell.Linear.ShowsReadProblem, shell.Linear.Filter("team").Value, LastWorkQuery().Team));
    }, Token);
}
