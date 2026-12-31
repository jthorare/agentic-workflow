using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>Home's Needs-you header and card agree on the setup rows whether or not the first setup read has answered (A-6, #1060).</summary>
[Lane(TestLane.Unit)]
public sealed class ShellSetupCountTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.UiScenarios("commands", "extra-approve-all-ready") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The fixture's three rows (a decision, a failure, a profile row) and the two setup rows.
    private static RouteAnswer ThreeAndTwoSetup()
    {
        var list = GoldenFiles.Node("needs-you", "fixture");
        var rows = list["rows"]!.AsArray();
        foreach (var row in JsonNode.Parse(GoldenFiles.UiScenarios("needs-you", "extra-setup-rows"))!["rows"]!.AsArray().ToArray())
        {
            rows.Add(JsonNode.Parse(row!.ToJsonString()));
        }

        return new RouteAnswer(System.Net.HttpStatusCode.OK, list.ToJsonString());
    }

    private async Task<ShellViewModel> Connected(Func<ShellViewModel, bool> ready)
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal && ready(shell), Token);
        return shell;
    }

    [Fact]
    public Task While_the_first_setup_read_is_out_the_header_and_the_card_both_count_every_row() => UiThread.Run(async () =>
    {
        _server.NeedsYouView = ThreeAndTwoSetup();
        _server.SetupGate = new TaskCompletionSource();
        var shell = await Connected(s => s.NeedsYou.Count > 0 && s.Setup.IsReading);

        Assert.Equal((4, 4), (shell.NeedsYou.Count, shell.NeedsYou.Rows.Count));   // a read that has not answered holds nothing back: the header can't jump when it does
        Assert.StartsWith("4 need you", shell.Attention.SummaryLine, StringComparison.Ordinal);
        _server.SetupGate.SetResult();
    }, Token);

    [Fact]
    public Task When_the_first_read_leaves_a_step_open_only_the_row_of_the_step_the_line_names_stays_out() => UiThread.Run(async () =>
    {
        _server.NeedsYouView = ThreeAndTwoSetup();
        _server.SetupAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, SetupFixture.With("extra-priority-mix", "profile", "done").ToJsonString());   // the first open step is mcp (the recipes step is dropped)
        var shell = await Connected(s => s.Setup.IsHomeLineShown);

        Assert.Equal("mcp", shell.Setup.HomeStepId);
        Assert.Equal((2, 2), (shell.NeedsYou.Count, shell.NeedsYou.Rows.Count));   // the decision and the failure: both setup:mcp rows (the fixture's and the extra) are the line's; setup:recipes never shows
        Assert.StartsWith("2 need you", shell.Attention.SummaryLine, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task When_the_first_read_finds_setup_finished_the_setup_rows_come_back_in_both() => UiThread.Run(async () =>
    {
        _server.NeedsYouView = ThreeAndTwoSetup();
        _server.SetupAnswer = RouteAnswer.Api("setup", "all-done");
        var shell = await Connected(s => s.Setup.IsFinished);

        Assert.Equal((4, 4), (shell.NeedsYou.Count, shell.NeedsYou.Rows.Count));
        Assert.StartsWith("4 need you", shell.Attention.SummaryLine, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task The_retired_setup_recipes_row_is_in_no_row_and_no_count_while_another_setup_row_stays() => UiThread.Run(async () =>
    {
        _server.NeedsYouView = ThreeAndTwoSetup();
        _server.SetupAnswer = RouteAnswer.Api("setup", "all-done");
        var shell = await Connected(s => s.Setup.IsFinished);

        Assert.DoesNotContain(shell.NeedsYou.Rows, r => r.Id == "setup:recipes");
        Assert.Contains(shell.NeedsYou.Rows, r => r.Id == "setup:mcp");
        Assert.Equal(shell.NeedsYou.Rows.Count, shell.NeedsYou.Count);   // the badge and tray read this count
    }, Token);

    // #2781: the decision and the setup:mcp row the Home line names. Home lists one row, so every count says 1.
    [Fact]
    public Task The_title_the_badge_the_tray_and_the_announcement_count_the_rows_Home_lists_not_the_setup_row_its_line_names() => UiThread.Run(async () =>
    {
        var list = GoldenFiles.Node("needs-you", "fixture");
        var rows = list["rows"]!.AsArray();
        foreach (var row in rows.ToArray().Where(r => !((string)r!["id"]!).StartsWith("decision:", StringComparison.Ordinal) && !string.Equals((string)r!["id"]!, "setup:mcp", StringComparison.Ordinal)))
        {
            _ = rows.Remove(row);
        }

        _server.NeedsYouView = new RouteAnswer(System.Net.HttpStatusCode.OK, list.ToJsonString());
        _server.SetupAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, SetupFixture.With("extra-priority-mix", "profile", "done").ToJsonString());   // the first open step is mcp
        var shell = await Connected(s => s.Setup.IsHomeLineShown);

        Assert.Equal("mcp", shell.Setup.HomeStepId);
        _ = Assert.Single(shell.NeedsYou.Rows);
        Assert.StartsWith("1 need you", shell.Attention.SummaryLine, StringComparison.Ordinal);
        Assert.Equal(("(1) Needs you · Sindri", 1, 1, "1 now need you"), (shell.WindowTitle, shell.Attention.Badge, shell.Attention.Tray.Count, shell.NeedsYouAnnouncement));
    }, Token);
}
