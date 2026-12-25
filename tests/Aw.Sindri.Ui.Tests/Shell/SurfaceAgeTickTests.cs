using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Jobs;
using Aw.Sindri.Ui.Tests.Projects;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Connections;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>#3347: ended agent rows, connection tiles, project cards and sheets, review rows, sandbox check, item sheet and Linear comments move their age text with the clock.</summary>
[Lane(TestLane.Unit)]
public sealed class SurfaceAgeTickTests
{
    private const string LedProjectId = "linear:project/00000000-0000-4000-8000-000000000001";
    private const string AttachedProjectId = "prj_00000000000000000000000008";

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell(FakeTimeProvider clock)
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        return shell;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Fact]
    public Task Ended_agent_session_row_age_ticks_every_second_without_waiting_for_poll() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-16T12:04:10Z", CultureInfo.InvariantCulture));
        _server.SessionAnswer = RouteAnswer.Api("sessions", "recently-ended");
        var shell = await Shell(clock);
        shell.GoTo(PageId.Agents);
        await Until(() => shell.Agents.Ended.Count == 1);
        var ended = shell.Agents.Ended[0];
        var callsBefore = _server.SessionsCalls;
        Assert.Equal("ended 10s ago", ended.EndedText);

        clock.Advance(TimeSpan.FromSeconds(2));

        await Until(() => string.Equals(ended.EndedText, "ended 12s ago", StringComparison.Ordinal));
        Assert.Contains("ended 12s ago", ended.Name, StringComparison.Ordinal);
        Assert.Equal(callsBefore, _server.SessionsCalls);
    }, Token);

    [Fact]
    public Task Connection_tile_raises_last_used_change_as_the_clock_moves() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(JobsFixture.Now);
        _ = _server.SeedConnection(FakeSindriApi.ConnectionRow("linear:work") with { LastRefreshedAt = clock.GetUtcNow() - TimeSpan.FromMinutes(5) });
        var shell = await Shell(clock);
        shell.GoTo(PageId.Connections);
        await Until(() => shell.Connections.Rows.Count == 1);
        var tile = shell.Connections.Tiles.First(t => string.Equals(t.Id, "linear", StringComparison.Ordinal));
        Assert.Equal("Last used 5m ago", tile.LastUsedText);
        var notified = false;
        tile.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ServiceTileViewModel.LastUsedText), StringComparison.Ordinal))
            {
                notified = true;
            }
        };

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => notified);
        Assert.Equal("Last used 6m ago", tile.LastUsedText);
    }, Token);

    [Fact]
    public Task Project_card_footer_and_row_age_tick_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(JobsFixture.Now);
        var list = ProjectsFixture.Golden("mixed");
        list["projects"]![0]!["lastActivity"] = "2026-01-01T00:00:00.0000000Z";   // why: the mixed golden lists projects
        _server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        var shell = await Shell(clock);
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(() => !shell.Projects.IsLoading && shell.Projects.Groups.Count > 0);
        var card = shell.Projects.Groups.SelectMany(g => g.Cards).First(c => string.Equals(c.Id, LedProjectId, StringComparison.Ordinal));
        Assert.Equal("5m", card.AgeText);
        Assert.Contains("5m ago", card.FooterText, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(card.AgeText, "6m", StringComparison.Ordinal));
        Assert.Contains("6m ago", card.FooterText, StringComparison.Ordinal);
        Assert.Contains("6m", card.RowName, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Project_sheet_activity_age_ticks_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(JobsFixture.Now);
        var one = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!;   // why: the golden is a JSON object
        one["project"]!["lastActivity"] = "2026-01-01T00:00:00.0000000Z";   // why: the golden carries a project
        _server.ProjectAnswers[AttachedProjectId] = new RouteAnswer(HttpStatusCode.OK, one.ToJsonString());
        var shell = await Shell(clock);
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(AttachedProjectId)));
        await Until(() => shell.ProjectSheet.IsShown);
        Assert.Equal("Active 5m ago", shell.ProjectSheet.ActivityText);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(shell.ProjectSheet.ActivityText, "Active 6m ago", StringComparison.Ordinal));
    }, Token);

    [Fact]
    public Task Review_row_age_ticks_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2025-12-29T12:05:00Z", CultureInfo.InvariantCulture));
        var shell = await Shell(clock);
        shell.GoTo(PageId.Reviews);
        await Until(() => shell.Reviews.Groups.Count > 0 && shell.Reviews.Groups[0].Sections.Count > 0 && shell.Reviews.Groups[0].Sections[0].Rows.Count > 0);
        var row = shell.Reviews.Groups[0].Sections[0].Rows[0];
        Assert.Equal("5 min", row.Age);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(row.Age, "6 min", StringComparison.Ordinal));
        Assert.Contains("6 min", row.AutomationName, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Sandbox_checked_age_ticks_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-28T09:05:00Z", CultureInfo.InvariantCulture));
        var shell = await Shell(clock);
        shell.GoTo(PageId.System);
        await Until(() => string.Equals(shell.Health.Sandbox.Check.CheckedText, "Checked 5m ago", StringComparison.Ordinal));

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(shell.Health.Sandbox.Check.CheckedText, "Checked 6m ago", StringComparison.Ordinal));
    }, Token);

    [Fact]
    public Task Item_sheet_age_and_status_line_tick_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(A.Noon);
        var shell = await Shell(clock);
        shell.OpenItem(A.NewItem);
        await Until(() => shell.Item.HasItem);
        Assert.Equal("5m", shell.Item.Age);
        Assert.EndsWith(" for 5m", shell.Item.StatusLine, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(shell.Item.Age, "6m", StringComparison.Ordinal));
        Assert.EndsWith(" for 6m", shell.Item.StatusLine, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Linear_issue_sheet_comment_ages_tick_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2025-12-31T23:35:00Z", CultureInfo.InvariantCulture));
        var shell = await Shell(clock);
        shell.Navigate(new DeepLink(DeepLinkKind.Issue, "ENG-12"));
        await Until(() => shell.IssueSheet.IsShown);
        var (flat, head) = (shell.IssueSheet.Comments[0], shell.IssueSheet.Threads.Threads[0].Head);
        Assert.Equal("5m ago", shell.IssueSheet.Comments[0].When);
        Assert.Equal("5m ago", shell.IssueSheet.Threads.Threads[0].Head!.When);   // why: the golden's comment is a thread head

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(shell.IssueSheet.Comments[0].When, "6m ago", StringComparison.Ordinal));
        Assert.Equal("6m ago", shell.IssueSheet.Threads.Threads[0].Head!.When);   // why: same thread head after tick
        Assert.Same(flat, shell.IssueSheet.Comments[0]);   // why: a rebuilt comment loses the text selection and the focused link (#3347)
        Assert.Same(head, shell.IssueSheet.Threads.Threads[0].Head);
    }, Token);
}
