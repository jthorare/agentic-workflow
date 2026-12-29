using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class NeedsYouFlowTests : IDisposable
{
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
    private const string Rows = $$"""
        {"rows":[{"id":"decision:DEC-1","kind":"decision","label":"decision","subject":{"kind":"decision","id":"DEC-1"},"item":null,"title":"Approve push to main?","reason":"asked by a session",
        "repo":"demo","urgency":"pulse","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":"Decide","actions":["Decide"],"cli":"sindri decide DEC-1 accept"}],"empty":null,"asOf":{{AsOf}}}
        """;
    private const string Decisions = $$"""
        {"decisions":[{"id":"DEC-1","kind":"accept-request","class":"decision","label":"decision","item":null,"itemVersion":0,"repo":"demo","question":"Push?","options":[
        {"id":"accept","label":"Approve","rejectLike":false,"cli":"x"},{"id":"decline","label":"Decline","rejectLike":true,"cli":"y"}],"recommended":"accept","state":"pending","filedBy":"session:cli",
        "filedAt":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"actions":["Decide"],"cli":"x"}],"empty":null,"asOf":{{AsOf}}}
        """;

    private const string Question = $$"""
        {"rows":[{"id":"question:nightly@3:12:ask","kind":"question","label":"workflow","subject":{"kind":"workflowRun","id":"nightly.3:12"},"item":null,"title":"Ship it?","reason":"a run asks",
        "repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}],"empty":null,"asOf":{{AsOf}}}
        """;

    private const string AgentAsks = $$"""
        {"rows":[{"id":"agent-asks:crd-1","kind":"agent-asks","label":"agent · asked you a question","subject":{"kind":"card","id":"crd-1"},"item":null,"title":"Print the delivery list","reason":"The agent asked you a question.",
        "repo":"demo","urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":null,"actions":[],"cli":"sindri board card agent crd-1"}],"empty":null,"asOf":{{AsOf}}}
        """;

    private readonly CannedSindri _sindri = new();
    private readonly FakeAppLock _owner = new();
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;

    public NeedsYouFlowTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        secrets.Save(computer, new StoredLink(Credential: new DeviceCredential("made-up")), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        _http = new HttpClient(_sindri);
        _tab = new NeedsYouViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), _owner, new FakeTimeProvider(KnownInstants.Epoch));
        _sindri.On("GET /sindri/needs-you", Rows);
        _sindri.On("GET /sindri/decisions", Decisions);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task The_list_says_from_when_it_is_after_a_lost_link_or_a_failed_read()
    {
        IPhoneTab page = _tab;
        await _tab.Load();
        Assert.Null(_tab.Old);
        var told = new List<string?>();
        _tab.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        page.LinkLost();
        Assert.StartsWith("Last read ", _tab.Old, StringComparison.Ordinal);
        Assert.Contains(nameof(NeedsYouViewModel.Old), told);
        await _tab.Load();
        Assert.Null(_tab.Old);

        _sindri.Drop("GET /sindri/needs-you");
        await _tab.Load();
        Assert.StartsWith("Last read ", _tab.Old, StringComparison.Ordinal);

        _sindri.On("GET /sindri/needs-you", Rows);
        await _tab.Load();
        Assert.Null(_tab.Old);
    }

    [Fact]
    public async Task What_waits_is_listed_with_the_choice_that_changes_nothing_first()
    {
        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal(("Approve push to main?", "Push?"), (card.Title, card.Question));
        Assert.Equal(["Decline", "Approve"], card.Choices.Select(static c => c.Label), StringComparer.Ordinal);
        Assert.All(_sindri.Tokens, static t => Assert.Equal("made-up", t));
    }

    [Fact]
    public async Task Nothing_needs_you_is_claimed_only_while_the_tab_is_on_and_read_since_the_link_was_lost()
    {
        IPhoneTab page = _tab;
        _sindri.On("GET /sindri/needs-you", $$"""{"rows":[],"empty":null,"asOf":{{AsOf}}}""");
        await _tab.Load();
        Assert.False(_tab.IsEmpty);
        page.Shown(true);
        Assert.True(_tab.IsEmpty);

        page.Shown(false);
        Assert.False(_tab.IsEmpty);
        page.Shown(true);
        Assert.True(_tab.IsEmpty);

        page.LinkLost();
        Assert.False(_tab.IsEmpty);
        await _tab.Load();
        Assert.True(_tab.IsEmpty);
    }

    [Fact]
    public async Task After_a_failed_read_it_no_longer_claims_that_nothing_needs_you()
    {
        IPhoneTab page = _tab;
        _sindri.On("GET /sindri/needs-you", $$"""{"rows":[],"empty":null,"asOf":{{AsOf}}}""");
        page.Shown(true);
        await _tab.Load();
        var told = true;   // what the page was last told
        _tab.PropertyChanged += (_, e) => told = string.Equals(e.PropertyName, nameof(_tab.IsEmpty), StringComparison.Ordinal) ? _tab.IsEmpty : told;
        _sindri.Drop("GET /sindri/needs-you");

        await _tab.Load();

        Assert.False(told);
        Assert.False(_tab.IsEmpty);
        Assert.NotNull(_tab.Problem);
    }

    [Fact]
    public async Task With_the_link_lost_and_nothing_listed_it_says_when_it_last_read()
    {
        IPhoneTab page = _tab;
        _sindri.On("GET /sindri/needs-you", $$"""{"rows":[],"empty":null,"asOf":{{AsOf}}}""");
        page.Shown(true);
        Assert.Null(_tab.Old);
        await _tab.Load();
        Assert.Null(_tab.Old);

        page.Shown(false);
        page.LinkLost();

        Assert.StartsWith("Last read ", _tab.Old, StringComparison.Ordinal);
        page.Shown(true);
        await _tab.Load();
        Assert.Null(_tab.Old);
    }

    [Fact]
    public async Task An_asking_agent_shows_its_cards_title_and_words_and_offers_no_answer()
    {
        _sindri.On("GET /sindri/needs-you", AgentAsks);

        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal(("Print the delivery list", "The agent asked you a question."), (card.Title, card.Line));
        Assert.Empty(card.Choices);
    }

    [Theory]
    [InlineData("agent-asks", "Only the agent's terminal takes this answer. Open this card on Boards and tap Open terminal, or answer on the computer.")]
    [InlineData("agent-back", "This phone can't bring an agent back. Do it on the computer, in Needs you.")]
    [InlineData("run-failed", "This phone can't run it again. Open the run on the computer.")]
    [InlineData("workflow-notify", "This phone can't clear a note. Dismiss it on the computer, in Needs you.")]
    [InlineData("connection", "Signing in happens on the computer: open Connections in Sindri.")]
    [InlineData("setup", "This phone can't set things up. Open setup in Sindri on the computer.")]
    [InlineData("failure", "This phone can't act on services. Open the service in Sindri on the computer.")]
    [InlineData("park", "Open Sindri on the computer to act on this.")]
    public async Task A_row_with_no_answer_here_says_why_and_where_to_go(string kind, string words)
    {
        _sindri.On("GET /sindri/needs-you", AgentAsks.Replace("\"kind\":\"agent-asks\"", $"\"kind\":\"{kind}\"", StringComparison.Ordinal));

        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal((true, words), (card.OnComputerOnly, card.Elsewhere));
    }

    [Fact]
    public async Task A_question_with_choices_is_a_button_for_each_in_its_order_and_sends_the_one_tapped()
    {
        _sindri.On("GET /sindri/needs-you", Question.Replace("\"cli\":\"x\"", "\"cli\":\"x\",\"choices\":[\"yes\",\"not yet\",\"no\"]", StringComparison.Ordinal));
        _sindri.On("POST /sindri/workflow-runs/nightly%403%3A12/nodes/ask/answer", "{}");
        await _tab.Load();
        var card = Assert.Single(_tab.Cards);
        Assert.Equal((false, false), (card.TakesReply, card.OnComputerOnly));
        Assert.Equal(["yes", "not yet", "no"], card.Choices.Select(static c => c.Label), StringComparer.Ordinal);

        await card.Choices[1].Send.Run();

        var body = Assert.Single(_sindri.Bodies);
        Assert.Contains("\"choice\":\"not yet\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"text\":\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_choice_that_the_owner_does_not_confirm_is_not_sent()
    {
        Offers("yes", "no");
        await _tab.Load();
        _owner.Passes = false;

        await Assert.Single(_tab.Cards).Choices[1].Send.Run();

        Assert.DoesNotContain("POST /sindri/workflow-runs/nightly%403%3A12/nodes/ask/answer", _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_question_whose_choices_change_is_a_new_card()
    {
        Offers("yes", "no");
        await _tab.Load();
        var first = Assert.Single(_tab.Cards);
        await _tab.Load();
        Assert.Same(first, Assert.Single(_tab.Cards));

        Offers("yes", "not yet");
        await _tab.Load();

        Assert.Equal(["yes", "not yet"], Assert.Single(_tab.Cards).Choices.Select(static c => c.Label), StringComparer.Ordinal);
    }

    // A choice has no length limit and may hold line breaks: the button folds them, and what is sent stays as Sindri wrote it.
    [Fact]
    public async Task A_choice_with_line_breaks_reads_as_one_line_and_is_sent_exactly()
    {
        _sindri.On("POST /sindri/workflow-runs/nightly%403%3A12/nodes/ask/answer", "{}");
        Offers("ship it\\r\\nto the test store\\nfirst");
        await _tab.Load();
        var choice = Assert.Single(Assert.Single(_tab.Cards).Choices);
        Assert.Equal("ship it to the test store first", choice.Label);

        await choice.Send.Run();

        Assert.Contains("\"choice\":\"ship it\\r\\nto the test store\\nfirst\"", Assert.Single(_sindri.Bodies), StringComparison.Ordinal);
    }

    private void Offers(params string[] choices) => _sindri.On(
        "GET /sindri/needs-you", Question.Replace("\"cli\":\"x\"", $"\"cli\":\"x\",\"choices\":[\"{string.Join("\",\"", choices)}\"]", StringComparison.Ordinal));

    [Fact]
    public async Task A_yes_that_the_owner_does_not_confirm_is_not_sent()
    {
        await _tab.Load();
        _owner.Passes = false;

        await _tab.Cards[0].Choices[1].Send.Run();

        Assert.DoesNotContain("POST /sindri/decisions/DEC-1", _sindri.Calls, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData(""","highRisk":null""", 1)]
    [InlineData(""","highRisk":true""", 1)]
    [InlineData(""","highRisk":false""", 0)]
    public async Task A_yes_asks_for_the_owner_unless_the_row_is_said_to_be_low_risk(string risk, int asked)
    {
        _sindri.On("GET /sindri/needs-you", Rows.Replace("\"recordedOnly\":false", "\"recordedOnly\":false" + risk, StringComparison.Ordinal));
        await _tab.Load();

        await _tab.Cards[0].Choices[1].Send.Run();

        Assert.Equal(asked, _owner.Asked.Count);
    }

    [Fact]
    public async Task A_card_that_did_not_change_stays_and_one_that_became_risky_asks_for_the_owner()
    {
        const string Route = "GET /sindri/needs-you";
        static string Risk(string value) => Rows.Replace("\"recordedOnly\":false", "\"recordedOnly\":false,\"highRisk\":" + value, StringComparison.Ordinal);
        _sindri.On(Route, Risk("false"));
        await _tab.Load();
        var first = Assert.Single(_tab.Cards);

        await _tab.Load();
        Assert.Same(first, Assert.Single(_tab.Cards));

        _sindri.On(Route, Risk("true"));
        await _tab.Load();
        await _tab.Cards[0].Choices[1].Send.Run();
        _ = Assert.Single(_owner.Asked);
    }

    [Fact]
    public async Task A_connection_that_drops_on_the_answer_sends_it_once_and_reads_again()
    {
        await _tab.Load();

        await _tab.Cards[0].Choices[1].Send.Run();

        Assert.Equal(1, _sindri.Calls.Count(static c => c.StartsWith("POST ", StringComparison.Ordinal)));
        Assert.Equal(2, _sindri.Calls.Count(static c => string.Equals(c, "GET /sindri/needs-you", StringComparison.Ordinal)));
        Assert.NotNull(_tab.Refused.Text);
    }

    [Fact]
    public async Task A_draft_survives_refresh_only_while_its_question_stays_open()
    {
        const string Route = "GET /sindri/needs-you";
        _sindri.On(Route, Question);
        await _tab.Load();
        Assert.Single(_tab.Cards).Reply = "still typing";

        await _tab.Load();
        Assert.Equal("still typing", Assert.Single(_tab.Cards).Reply);

        _sindri.On(Route, Question.Replace(":12:ask", ":13:ask", StringComparison.Ordinal));
        await _tab.Load();
        Assert.Empty(Assert.Single(_tab.Cards).Reply);

        _sindri.On(Route, Question);
        await _tab.Load();
        Assert.Empty(Assert.Single(_tab.Cards).Reply);
    }

    [Fact]
    public async Task A_workflow_question_is_answered_once_after_the_owner_confirms()
    {
        const string Answer = "POST /sindri/workflow-runs/nightly%403%3A12/nodes/ask/answer";
        _sindri.On("GET /sindri/needs-you", Question);
        _sindri.On(Answer, """{"run":"nightly@3:12","node":"ask","answer":"yes","answeredBy":"device"}""");
        await _tab.Load();
        var card = Assert.Single(_tab.Cards);
        card.Reply = "yes";

        await card.SendReply!.Run();

        Assert.Equal(1, _sindri.Calls.Count(static c => string.Equals(c, Answer, StringComparison.Ordinal)));
        _ = Assert.Single(_owner.Asked);
    }

    [Fact]
    public async Task What_was_read_stays_when_the_next_read_fails()
    {
        await _tab.Load();
        _sindri.Drop("GET /sindri/needs-you");

        await _tab.Load();

        _ = Assert.Single(_tab.Cards);
        Assert.NotNull(_tab.Problem);
    }
}
