using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>Home's Needs you is one request per refresh, and an unchanged list leaves the rows alone (#2953).</summary>
[Lane(TestLane.Unit)]
public sealed class NeedsYouOneReadTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), QueueView = RouteAnswer.UiScenarios("queue", "extra-p4-waiting") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Connected()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal && shell.Queue.Total > 0 && _server.NeedsYouCalls > 0 && shell.Attention.Badge > 0 && shell.Health.ViewReads > 0, Token);
        return shell;
    }

    private async Task Refresh(ShellViewModel shell, long sequence)
    {
        var reads = shell.Health.ViewReads;
        _clock.Advance(HealthViewModel.RefreshEvery);   // a second round of reads waits this long after the one before (§9.2)
        _server.Push(A.Event(sequence, "service.ran"));
        await ShellWait.Until(shell, () => shell.Health.ViewReads > reads, Token);
    }

    private static NeedsYouRowViewModel DecisionRow(ShellViewModel shell) =>
        shell.NeedsYou.Seen.Rows.First(static r => string.Equals(r.Entry.Kind, NeedsYouKinds.Decision, StringComparison.Ordinal));

    [Fact]
    public Task A_decision_rows_buttons_come_from_the_one_needs_you_request() => UiThread.Run(async () =>
    {
        var shell = await Connected();

        await Refresh(shell, 70);

        Assert.Empty(_server.DecisionQueries);
        Assert.Equal(["accept", "decline"], DecisionRow(shell).Entry.Actions.Select(static a => a.OptionId), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task An_unchanged_list_leaves_the_rows_untouched_but_for_their_age() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        await Refresh(shell, 71);
        var row = DecisionRow(shell);
        var entry = row.Entry;
        List<string?> raised = [];
        row.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        List<string?> redrawn = [];
        shell.NeedsYou.PropertyChanged += (_, e) => redrawn.Add(e.PropertyName);
        await Refresh(shell, 72);

        Assert.Same(row, DecisionRow(shell));
        Assert.Same(entry, row.Entry);
        Assert.NotEmpty(raised);
        string[] ageDrawn = [nameof(NeedsYouRowViewModel.Age), nameof(NeedsYouRowViewModel.Details), nameof(NeedsYouRowViewModel.PrimaryDetails), nameof(NeedsYouRowViewModel.MoreDetails)];
        Assert.All(raised, name => Assert.Contains(name, ageDrawn, StringComparer.Ordinal));
        Assert.Empty(redrawn);   // the list itself is not applied again: without the skip it would raise its rows
    }, Token);

    [Fact]
    public Task An_unchanged_list_moves_the_footer_the_failure_line_and_the_tray_ages() => UiThread.Run(async () =>
    {
        var served = GoldenFiles.Node("needs-you", "fixture");
        foreach (var each in served["rows"]!.AsArray())
        {
            each!["since"] = A.Noon.AddMinutes(-2);
        }

        _server.NeedsYouView = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
        var shell = await Connected();
        await Refresh(shell, 75);
        shell.Inbox.Select("failure:service:heartbeat");
        var row = shell.NeedsYou.Seen.Rows.Single(static r => string.Equals(r.Id, "failure:service:heartbeat", StringComparison.Ordinal));
        Assert.Contains(row.Details, static d => string.Equals(d.Value, "2m", StringComparison.Ordinal));   // the open sheet has read the lines
        List<string?> page = [];
        shell.Inbox.PropertyChanged += (_, e) => page.Add(e.PropertyName);
        List<string?> raised = [];
        row.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await Refresh(shell, 76);

        Assert.Contains(nameof(shell.Inbox.FooterRight), page, StringComparer.Ordinal);
        Assert.Equal("waiting 3m", shell.Inbox.FooterRight);
        Assert.Contains(nameof(shell.Inbox.FooterName), page, StringComparer.Ordinal);
        Assert.EndsWith("waiting 3m", shell.Inbox.FooterName, StringComparison.Ordinal);
        Assert.Contains(nameof(row.Details), raised, StringComparer.Ordinal);
        Assert.Contains(row.Details, static d => string.Equals(d.Value, "3m", StringComparison.Ordinal));
        Assert.NotEmpty(shell.Attention.Tray.Rows);
        Assert.All(shell.Attention.Tray.Rows, static r => Assert.Contains("3m", r.Label, StringComparison.Ordinal));
    }, Token);

    [Fact]
    public Task An_unchanged_list_still_moves_an_open_decisions_filed_line() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        await Refresh(shell, 73);
        shell.Navigate(new DeepLink(DeepLinkKind.Decision, DecisionRow(shell).Entry.Subject!.Id));
        List<string?> raised = [];
        shell.Decision.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        await Refresh(shell, 74);

        Assert.Contains("FiledLine", raised, StringComparer.Ordinal);
    }, Token);
}
