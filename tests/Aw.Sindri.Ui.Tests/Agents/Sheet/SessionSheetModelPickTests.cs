using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Sheet;

/// <summary>The agent and model in the session's header (issue 5696): what waits for the turn's end, taking it back, a refusal and a lock.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionSheetModelPickTests
{
    private const string Step = "claude-code/aaaaaaaa-0000-4000-8000-000000000001";
    private static readonly Uri _api = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<SessionSheetViewModel> Opened(string? pick)
    {
        Serve(pick);
        var sheet = new SessionSheetViewModel(_server);
        await sheet.Open(_api, Step, Token);
        await sheet.Agent.Load(Token);
        return sheet;
    }

    private void Serve(string? pick) => _server.SessionOneBody = (_, _) =>
    {
        var body = JsonNode.Parse(GoldenFiles.Api("sessions-id", "claude-tmux"))!.AsObject();
        _ = body.Remove("modelPick");
        if (pick is not null)
        {
            body["modelPick"] = JsonNode.Parse(pick);
        }

        return new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());
    };

    [Fact]
    public async Task A_pick_waits_under_the_agent_that_still_works_and_Keep_takes_it_back()
    {
        var sheet = await Opened("""{"model":"opus"}""");
        Assert.Equal(("claude-code · opus", true, string.Empty), (sheet.Agent.Text, sheet.Agent.IsOpenable, sheet.PickWaits));

        await sheet.Agent.Choose("claude-code", "haiku", Token);

        Assert.Equal(new ModelPickView("claude-code", "haiku"), Assert.Single(_server.ModelPicks));
        Assert.Equal(("claude-code · haiku takes over when this turn ends.", "Keep claude-code · opus"), (sheet.PickWaits, sheet.PickCancelText));

        await sheet.CancelPick(Token);

        Assert.Equal((2, string.Empty), (_server.ModelPicks.Count, sheet.PickWaits));
    }

    [Fact]
    public async Task The_wait_ends_when_a_read_serves_no_pick()
    {
        var sheet = await Opened("""{"pending":{"agent":"codex"}}""");
        Assert.Equal("codex takes over when this turn ends.", sheet.PickWaits);

        Serve("{}");
        await sheet.Refresh(_api, Token);

        Assert.Equal((string.Empty, "claude-code"), (sheet.PickWaits, sheet.Agent.Text));
    }

    [Fact]
    public async Task A_refused_pick_says_why_and_the_button_names_the_old_agent_again()
    {
        var sheet = await Opened("""{"model":"opus"}""");
        _server.ModelPickError = new Error("SND-AGENT-013", ErrorKind.Conflict, "codex is not signed in");

        await sheet.Agent.Choose("codex", model: null, Token);

        Assert.Equal(("codex is not signed in", "claude-code · opus", string.Empty), (sheet.PickError, sheet.Agent.Text, sheet.PickWaits));
    }

    [Fact]
    public async Task A_locked_session_names_the_reason_and_a_session_of_someone_else_shows_no_picker()
    {
        var sheet = await Opened("""{"lockedBy":"A skill step's agent can't be switched here."}""");
        Assert.Equal((true, false, "A skill step's agent can't be switched here."), (sheet.Agent.IsShown, sheet.Agent.IsOpenable, sheet.Agent.Tip));

        Assert.False((await Opened(pick: null)).Agent.IsShown);
    }
}
