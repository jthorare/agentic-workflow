using System.Net;
using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// What 'sindri board card wake' and 'board card agent' send and print (issue 6030; docs/teams/linux/seams.md sections 1 and 2): the wake posts the card, the text and
/// one request id to POST /sindri/agents/wake; a message that is delivered or waits exits 0, a delivery nobody can prove 3, a refusal 2, a Sindri that does not run 1.
/// The help and the two MCP tools say what the route does today.
/// </summary>
public sealed class CardWakeVerbsTests : IDisposable
{
    private const string Card = "crd_0123456789abcdef0123456789abcdef";
    private const string Id = "0b9f6c1e-52a4-4c3b-9d6e-0f1a2b3c4d5e";
    private const string Wake = "/sindri/agents/wake";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static string Answer(string outcome, string? note = null) =>
        $$"""{"requestId":"{{Id}}","card":"{{Card}}","outcome":"{{outcome}}","generation":4,"occupant":"step","launch":"lnc_1"{{(note is null ? string.Empty : $",\"note\":\"{note}\"")}}}""";

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json), stdoutIsTerminal: static () => true).Run(args, Token);
    }

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    private string Err => _error.ToString().ReplaceLineEndings("\n");

    // "resumed" speaks of the agent, so the line says what became of the text beside it (issue 7124)
    [Theory, Trait("Lane", "unit")]
    [InlineData("queued", 0)]
    [InlineData("delivered", 0)]
    [InlineData("uncertain", 3)]
    public async Task A_wake_that_resumes_the_agent_also_says_what_became_of_the_text(string text, int exit)
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.OK, Answer("resumed").Replace("\"generation\"", $"\"text\":\"{text}\",\"generation\"", StringComparison.Ordinal));

        var code = await Run(api, "card", "wake", Card, "--text", "The checks are red", "--request-id", Id);

        Assert.Equal((exit, $"resumed {Card} {Id}  text {text}\n"), (code, Out));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("delivered", null, 0, "delivered " + Card + " " + Id + "\n")]
    [InlineData("queued", "It arrives when the agent's turn ends", 0, "queued " + Card + " " + Id + "  It arrives when the agent's turn ends\n")]
    [InlineData("uncertain", null, 3, "uncertain " + Card + " " + Id + "\n")]
    public async Task A_wake_posts_the_card_the_text_and_the_id_and_prints_what_became_of_it(string outcome, string? note, int exit, string line)
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.OK, Answer(outcome, note));

        var code = await Run(api, "card", "wake", Card, "--text", "The checks are red", "--request-id", Id);

        Assert.Equal((exit, line, string.Empty), (code, Out, Err));
        var post = api.Calls[^1];
        Assert.Equal(("POST", Wake), (post.Method, post.Path));
        using var sent = JsonDocument.Parse(post.Body!);
        Assert.Equal((Card, "The checks are red", Id), (sent.RootElement.GetProperty("card").GetString(), sent.RootElement.GetProperty("text").GetString(), sent.RootElement.GetProperty("requestId").GetString()));
    }

    private static RoutedApi Seated(string seat = "4") => new RoutedApi()
        .OnRaw($"/sindri/boards/cards/{Card}/agent", HttpStatusCode.OK, $$"""{"generation":{{seat}},"occupant":"none","state":"ended","route":"wake","resumable":false,"queued":0,"waiting":[]}""");

    [Fact, Trait("Lane", "unit")]
    public async Task A_wake_with_a_chosen_agent_reads_the_seat_and_sends_its_number()
    {
        var api = Seated().OnPostRaw(Wake, HttpStatusCode.OK, Answer("delivered"));

        var code = await Run(api, "card", "wake", Card, "--text", "Start", "--agent", "codex");

        Assert.Equal((0, string.Empty), (code, Err));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal(("codex", 4L), (sent.RootElement.GetProperty("provider").GetString(), sent.RootElement.GetProperty("expectSeat").GetInt64()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_given_seat_number_is_sent_as_it_is_and_the_seat_is_not_read()
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.OK, Answer("delivered"));

        var code = await Run(api, "card", "wake", Card, "--text", "Start", "--agent", "codex", "--seat", "3");

        Assert.Equal((0, string.Empty), (code, Err));
        var post = Assert.Single(api.Calls, static c => c.Path.StartsWith("/sindri/agents", StringComparison.Ordinal) || c.Path.EndsWith("/agent", StringComparison.Ordinal));
        using var sent = JsonDocument.Parse(post.Body!);
        Assert.Equal(3L, sent.RootElement.GetProperty("expectSeat").GetInt64());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_choice_names_the_id_and_the_seat_number_to_try_again_with()
    {
        var api = Seated().OnPostRaw(Wake, HttpStatusCode.Conflict, """{"type":"about:blank","title":"SND-WAKE-009","status":409,"detail":"Codex is not signed in"}""");

        var code = await Run(api, "card", "wake", Card, "--text", "x", "--agent", "codex", "--request-id", Id);

        Assert.Equal(2, code);
        Assert.Contains($"--request-id {Id} --seat 4", Err, StringComparison.Ordinal);
    }

    // the same call is refused each time, so the hint to send it again would lead nowhere
    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-WAKE-004")]
    [InlineData("SND-WAKE-005")]
    public async Task A_choice_refused_for_its_number_or_its_id_does_not_offer_the_same_call_again(string refusal)
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.Conflict, $$"""{"type":"about:blank","title":"{{refusal}}","status":409,"detail":"Refused"}""");

        var code = await Run(api, "card", "wake", Card, "--text", "x", "--agent", "codex", "--seat", "3", "--request-id", Id);

        Assert.Equal(2, code);
        Assert.StartsWith(refusal + " ", Err, StringComparison.Ordinal);
        Assert.DoesNotContain("--request-id", Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_seat_that_cannot_be_read_sends_nothing()
    {
        var api = new RoutedApi().OnRaw($"/sindri/boards/cards/{Card}/agent", HttpStatusCode.NotFound, """{"type":"about:blank","title":"SND-BOARD-001","status":404,"detail":"No such card"}""");

        var code = await Run(api, "card", "wake", Card, "--text", "x", "--agent", "codex");

        Assert.Equal(2, code);
        Assert.DoesNotContain(api.Calls, static c => string.Equals(c.Method, "POST", StringComparison.Ordinal));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("card", "wake", "--pr", "o/n#1", "--text", "x", "--agent", "codex")]           // no card to read the seat of
    [InlineData("card", "wake", Card, "--text", "x", "--seat", "3")]                            // a number and no agent
    [InlineData("card", "wake", Card, "--text", "x", "--agent", "codex", "--seat", "three")]
    [InlineData("card", "wake", Card, "--text", "x", "--agent", "codex", "--seat", "-1")]
    public async Task A_choice_without_a_seat_to_name_is_refused_and_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Run(api, args);

        Assert.Equal((2, string.Empty, 0), (code, Out, api.Calls.Count));
        Assert.Contains("usage: sindri ", Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_wake_sends_the_repo_named_for_a_card_that_has_none()
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.OK, Answer("delivered"));

        var code = await Run(api, "card", "wake", Card, "--text", "Start", "--repo", "acme/web");

        Assert.Equal(0, code);
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal("acme/web", sent.RootElement.GetProperty("repo").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_wake_by_pull_request_sends_the_pull_and_no_card()
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.OK, Answer("delivered"));

        var code = await Run(api, "card", "wake", "--pr", "jthorare/web#7", "--text", "Rebase it");

        Assert.Equal(0, code);
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal("jthorare/web#7", sent.RootElement.GetProperty("pull").GetString());
        Assert.False(sent.RootElement.TryGetProperty("card", out var card) && card.ValueKind != JsonValueKind.Null);
        Assert.True(Guid.TryParseExact(sent.RootElement.GetProperty("requestId").GetString(), "D", out _));   // no --request-id: the verb makes one
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Json_prints_the_routes_own_body()
    {
        var served = Answer("queued", "It arrives when the agent's turn ends");
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.OK, served);

        var code = await Run(api, "card", "wake", Card, "--text", "x", "--json");

        Assert.Equal((0, served + "\n", string.Empty), (code, Out, Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_wake_exits_2_and_names_the_id_to_try_again_with()
    {
        var api = new RoutedApi().OnPostRaw(Wake, HttpStatusCode.Conflict, """{"type":"about:blank","title":"SND-WAKE-006","status":409,"detail":"The card's queue is full"}""");

        var code = await Run(api, "card", "wake", Card, "--text", "x", "--request-id", Id);

        Assert.Equal((2, string.Empty), (code, Out));
        Assert.StartsWith("SND-WAKE-006 The card's queue is full", Err, StringComparison.Ordinal);
        Assert.Contains("--request-id " + Id, Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sindri_that_does_not_run_exits_1_and_sends_nothing()
    {
        var api = new RoutedApi();
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        var verbs = new CardWakeVerbs(client, new Output(_out, _error, SliceHarness.Json), static (_, _) => Task.FromResult<Kernel.Error?>(SindriErrors.NotRunning.With("Sindri is not running")));

        var code = await verbs.Run(["card", "wake", Card, "--text", "x"], Token);

        Assert.Equal((1, string.Empty, 0), (code, Out, api.Calls.Count));
        Assert.StartsWith("SND-API-001 ", Err, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("card", "wake", Card)]                                   // no text
    [InlineData("card", "wake", Card, "--text", "x", "--stdin")]         // both
    [InlineData("card", "wake", "--text", "x")]                          // no card and no pull request
    [InlineData("card", "wake", Card, "--pr", "o/n#1", "--text", "x")]   // both
    [InlineData("card", "wake", Card, "--together")]                     // the agents that ended, not one card
    [InlineData("card", "wake", Card, "--text", "x", "--reply-id", Id)]  // 'reply''s flag: the wake's is --request-id
    public async Task A_wake_of_another_shape_is_the_usage_and_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Run(api, args);

        Assert.Equal((2, string.Empty, 0), (code, Out, api.Calls.Count));
        Assert.Contains("usage: sindri " + CardWakeVerbs.Usage, Err, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cancel_posts_the_id_and_prints_the_outcome()
    {
        var api = new RoutedApi().OnPostRaw(Wake + "/cancel", HttpStatusCode.OK, $$"""{"requestId":"{{Id}}","card":"{{Card}}","outcome":"cancelled","text":"x"}""");

        var code = await Run(api, "card", "wake", "--cancel", Id);

        Assert.Equal((0, $"cancelled {Id}\n", string.Empty), (code, Out, Err));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal(Id, sent.RootElement.GetProperty("requestId").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Together_brings_back_the_agents_that_the_read_names()
    {
        var api = new RoutedApi()
            .OnRaw("/sindri/agents/ended-together", HttpStatusCode.OK, $$"""{"ended":2,"at":"2026-01-01T04:57:00.0000000Z","terminalsClosed":true,"cards":["{{Card}}"],"coming":0,"back":0,"failed":[],"staying":["1 was on a finished card"]}""")
            .OnPostRaw("/sindri/agents/bring-back", HttpStatusCode.OK, $$"""{"cards":["{{Card}}"]}""");

        var code = await Run(api, "card", "wake", "--together");

        Assert.Equal((0, "asked 1 agent to come back, a few at a time; run it again to see how many are back\nthe others: 1 was on a finished card\n", string.Empty), (code, Out, Err));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal("2026-01-01T04:57:00.0000000Z", sent.RootElement.GetProperty("at").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Together_says_in_plain_words_that_a_press_found_nobody()
    {
        var api = new RoutedApi()
            .OnRaw("/sindri/agents/ended-together", HttpStatusCode.OK, $$"""{"ended":2,"at":"2026-01-01T04:57:00.0000000Z","terminalsClosed":true,"cards":["{{Card}}"],"coming":0,"back":0,"failed":[],"staying":[]}""")
            .OnPostRaw("/sindri/agents/bring-back", HttpStatusCode.OK, """{"cards":[]}""");

        var code = await Run(api, "card", "wake", "--together");

        Assert.Equal((0, "nothing was started: these agents were asked before, or their cards changed\n", string.Empty), (code, Out, Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Together_says_how_far_an_earlier_press_is_and_asks_nobody()
    {
        var api = new RoutedApi().OnRaw("/sindri/agents/ended-together", HttpStatusCode.OK,
            """{"ended":6,"at":"2026-01-01T04:57:00.0000000Z","terminalsClosed":true,"cards":[],"coming":2,"back":3,"failed":["Card 1 did not come back. Its start failed."],"staying":[]}""");

        var code = await Run(api, "card", "wake", "--together");

        Assert.Equal((0, "3 of 6 are back, 2 still to come, 1 did not come back\nCard 1 did not come back. Its start failed.\n", string.Empty), (code, Out, Err));
        Assert.All(api.Calls, static c => Assert.Equal("GET", c.Method));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Together_says_when_no_agent_comes_back()
    {
        var api = new RoutedApi().OnRaw("/sindri/agents/ended-together", HttpStatusCode.OK, """{"ended":0,"at":null,"terminalsClosed":false,"cards":[],"coming":0,"back":0,"failed":[],"staying":[]}""");

        var code = await Run(api, "card", "wake", "--together");

        Assert.Equal((0, "no agents to bring back\n", string.Empty), (code, Out, Err));
        Assert.All(api.Calls, static c => Assert.Equal("GET", c.Method));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Agent_reads_the_seat_and_prints_one_line()
    {
        var api = new RoutedApi().OnRaw($"/sindri/boards/cards/{Card}/agent", HttpStatusCode.OK,
            """{"generation":4,"occupant":"step","state":"working","route":"wake","resumable":false,"queued":1,"waiting":[]}""");

        var code = await Run(api, "card", "agent", Card);

        Assert.Equal((0, "step working  route wake  seat 4  waiting 1\n", string.Empty), (code, Out, Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Agent_says_that_an_idle_agents_work_runs_in_the_background()
    {
        var api = new RoutedApi().OnRaw($"/sindri/boards/cards/{Card}/agent", HttpStatusCode.OK,
            """{"generation":0,"occupant":"mate","state":"idle","route":"wake","resumable":true,"queued":0,"waiting":[],"backgroundSince":"2026-12-28T04:00:00Z"}""");

        var code = await Run(api, "card", "agent", Card);

        Assert.Equal((0, "mate idle · work runs in the background since 2026-12-28T04:00:00Z  route wake  seat 0  waiting 0\n", string.Empty), (code, Out, Err));
    }

    // The command and both tools reach a running agent since #6661. A text that calls all of it 'not built yet' sends an agent session away from a call that works.
    [Fact, Trait("Lane", "unit")]
    public void The_help_says_what_the_wake_does_and_its_exit_codes()
    {
        var line = Assert.Single(Usage.Text.Split('\n'), static l => l.TrimStart().StartsWith("sindri board card wake ", StringComparison.Ordinal));

        Assert.StartsWith("sindri " + CardWakeVerbs.Usage.Split(" | ")[0], line.TrimStart(), StringComparison.Ordinal);
        Assert.DoesNotContain("all three refuse", line, StringComparison.Ordinal);
        Assert.Contains("exit 0 delivered or waiting, 3 delivery unknown, 2 refused and nothing sent", line, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(BoardTools.AgentWake)]
    [InlineData(BoardTools.AgentGet)]
    public void The_tools_text_says_what_the_tool_does_today(string name)
    {
        var tool = Assert.Single(BoardTools.All, t => string.Equals(t.Name, name, StringComparison.Ordinal));

        Assert.DoesNotContain("Not built yet: it refuses", tool.Description, StringComparison.Ordinal);
    }
}
