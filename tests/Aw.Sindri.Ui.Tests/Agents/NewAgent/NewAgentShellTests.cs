using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>The New agent form in the shell (agents spec §15.4, §15.6; #3384): N opens it with the profile's repos and the last start, Esc keeps the text, and a 2xx selects the new row and asks for its pane.</summary>
[Lane(TestLane.Unit)]
public sealed partial class NewAgentShellTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { NeedsYouView = RouteAnswer.Api("needs-you", "empty"), SetupAnswer = RouteAnswer.SpecShaped("setup", "extra-priority-mix") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> OnAgents()
    {
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _records.Write(A.Record());
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        shell.GoTo(PageId.Agents);
        return shell;
    }

    [Fact]
    public Task N_on_the_Agents_page_opens_the_form_with_the_profiles_repos_and_the_last_agent() => UiThread.Run(async () =>
    {
        _server.LastStartAnswer = new(Repo: null, Agent: "codex");
        var shell = await OnAgents();

        var used = shell.Press("N");
        await ShellWait.Until(shell, () => shell.NewAgent.Repos.Count > 0, Token);   // the form is open at once; the repos land after

        Assert.True(used);
        Assert.True(shell.NewAgent.IsOpen);
        Assert.Equal("codex", shell.NewAgent.Agent.Id);
    }, Token);

    [Fact]
    public Task A_failed_setup_read_on_a_later_open_keeps_the_repos_that_loaded_before_3888() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        await shell.OpenNewAgent(Token);
        var (count, name) = (shell.NewAgent.Repos.Count, shell.NewAgent.Repo?.Name);
        Assert.True(count > 0);
        _server.SetupAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.InternalServerError, "SND-SETUP-001", "the setup read failed");

        shell.NewAgent.Close();
        await shell.OpenNewAgent(Token);

        Assert.Equal((count, name, true), (shell.NewAgent.Repos.Count, shell.NewAgent.Repo?.Name, shell.NewAgent.CanStart));
    }, Token);

    [Fact]
    public Task Esc_closes_the_form_and_N_brings_back_the_same_text() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        await shell.OpenNewAgent(Token);
        shell.NewAgent.Prompt = "fix the flaky test";

        _ = await shell.NewAgent.Press("Escape", ctrl: false, shift: false, Token);
        await shell.OpenNewAgent(Token);

        Assert.Equal((true, "fix the flaky test"), (shell.NewAgent.IsOpen, shell.NewAgent.Prompt));
    }, Token);

    [Fact]
    public Task A_2xx_asks_for_the_new_sessions_pane_and_selects_its_row() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        await shell.OpenNewAgent(Token);
        AgentStartedViewRef? asked = null;
        shell.AgentPaneRequested += (_, e) => asked = e.Started;

        await shell.NewAgent.Start(background: false, Token);

        var sent = Assert.Single(_server.Starts);
        Assert.Equal(("sindri-" + sent.ActId, sent.ActId), (asked?.Id, asked?.ActId));
    }, Token);

    [Fact]
    public Task A_2xx_selects_the_started_row_before_and_after_its_id_changes_3384() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        await shell.OpenNewAgent(Token);
        await shell.NewAgent.Start(background: false, Token);
        var act = Assert.Single(_server.Starts).ActId;
        var url = shell.Health.ApiUrl()!;

        // Before the fleet file: the Starting row's id is the tmux session name.
        var starting = AgentsPageFixture.Edited(list => Retarget(list, $"claude-code/sindri-{act}", $"sindri-{act}", act));
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, starting.ToJsonString());
        await shell.Agents.Refresh(url, Token);
        var before = shell.Agents.SelectedKey;

        // After it: the same session under the provider's own id.
        var found = AgentsPageFixture.Edited(list => Retarget(list, "claude-code/cccccccc-0000-4000-8000-000000000009", "cccccccc-0000-4000-8000-000000000009", act));
        _server.SessionAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, found.ToJsonString());
        await shell.Agents.Refresh(url, Token);

        Assert.Equal(($"claude-code/sindri-{act}", "claude-code/cccccccc-0000-4000-8000-000000000009"), (before, shell.Agents.SelectedKey));
    }, Token);

    [Fact]
    public Task Opening_the_form_reads_the_boards_and_sessions_and_one_press_opens_the_running_sessions_sheet_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var running = shell.Agents.Groups.SelectMany(g => g.Rows).First();
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"),
            [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "ABC-7"), Sessions: [running.Row.Id])],
            [],
            LeftBehind: 0));

        await shell.OpenNewAgent(Token);
        shell.NewAgent.Prompt = "take ABC-7";
        await ShellWait.Until(shell, () => shell.NewAgent.Similar.HasRows, Token);
        shell.NewAgent.GoToSession(Assert.Single(shell.NewAgent.Similar.Rows).Ref);

        Assert.Equal((false, new DeepLink(DeepLinkKind.Session, running.Ref)), (shell.NewAgent.IsOpen, shell.SheetLink));
    }, Token);

    [Fact]
    public Task A_failed_setup_read_still_reads_the_running_sessions_6113() => UiThread.Run(async () =>
    {
        var shell = await OnAgents();
        var running = shell.Agents.Groups.SelectMany(g => g.Rows).First();
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("repo:o:sindri", "sindri", [], Repo: "o/sindri"),
            [new BoardCardView(new BoardCardRowView("c1", "In Progress", "one", IssueKey: "ABC-7"), Sessions: [running.Row.Id])],
            [],
            LeftBehind: 0));
        _server.SetupAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.InternalServerError, "SND-SETUP-001", "the setup read failed");
        shell.NewAgent.Prompt = "take ABC-7";

        await shell.OpenNewAgent(Token);
        await ShellWait.Until(shell, () => shell.NewAgent.Similar.HasRows, Token);

        Assert.Equal(running.Ref, Assert.Single(shell.NewAgent.Similar.Rows).Ref);
    }, Token);

    // The first row becomes the started session: its address, id and tmux session name.
    private static void Retarget(System.Text.Json.Nodes.JsonObject list, string reference, string id, string act)
    {
        var row = list["sessions"]![0]!.AsObject();
        row["ref"] = reference;
        row["id"] = id;
        row["host"]!["session"] = "sindri-" + act;
    }
}
