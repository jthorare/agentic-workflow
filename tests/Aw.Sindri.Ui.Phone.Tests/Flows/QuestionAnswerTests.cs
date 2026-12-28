using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A workflow's question: what goes out with an answer, and where a refusal is said.</summary>
[Trait("Lane", "unit")]
public sealed class QuestionAnswerTests : IDisposable
{
    private const string Why = "The question changed since you read it.";
    private const string Refusal = $$"""{"title":"SND-HOME-017","detail":"{{Why}}"}""";
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;

    public QuestionAnswerTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), _clock);
        _sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_refused_answer_says_why_on_its_own_question_and_keeps_what_was_typed()
    {
        Waiting(Asked("first"), Asked("second"));
        _sindri.On(Answer("second"), Refusal, HttpStatusCode.Conflict);
        await _tab.Load();
        _tab.Cards[1].Reply = "Use 7411";

        await _tab.Cards[1].SendReply!.Run();

        Assert.Equal((null, Why, null), (_tab.Cards[0].Why.Text, _tab.Cards[1].Why.Text, _tab.Refused.Text));
        Assert.Equal("Use 7411", _tab.Cards[1].Reply);
        await _tab.Load();
        Assert.Equal(Why, _tab.Cards[1].Why.Text);
    }

    [Fact]
    public async Task The_reason_goes_to_the_line_at_the_bottom_when_the_question_is_gone()
    {
        Waiting(Asked("first"));
        _sindri.On(Answer("first"), Refusal, HttpStatusCode.Conflict);
        await _tab.Load();
        _tab.Cards[0].Reply = "Use 7411";
        var sending = _sindri.Hold(Answer("first"));
        var sent = _tab.Cards[0].SendReply!.Run();
        Waiting();
        sending.SetResult();
        await sent;

        Assert.Equal((0, Why), (_tab.Cards.Count, _tab.Refused.Text));
    }

    [Fact]
    public async Task A_question_that_also_takes_words_has_its_buttons_and_the_box()
    {
        Waiting(Asked("first", ""","choices":["yes","no"],"takesText":true"""));

        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal((2, true), (card.Choices.Count, card.TakesReply));
    }

    [Theory]
    [InlineData("""
        ,"choices":["yes"],"ask":123
        """, "\"ask\":123")]
    [InlineData(""","ask":123""", "\"ask\":123")]
    [InlineData("", null)]
    public async Task An_answer_names_the_version_of_the_question_that_was_shown(string fields, string? sent)
    {
        Waiting(Asked("first", fields));
        _sindri.On(Answer("first"), "{}");
        await _tab.Load();
        var card = Assert.Single(_tab.Cards);

        if (card.Choices.Count > 0)
        {
            await card.Choices[0].Send.Run();
        }
        else
        {
            card.Reply = "Use 7411";
            await card.SendReply!.Run();
        }

        var body = Assert.Single(_sindri.Bodies);
        if (sent is null)
        {
            Assert.DoesNotContain("\"ask\":1", body, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(sent, body, StringComparison.Ordinal);
        }
    }

    // A card that grows pushes the ones under it down, so a tap right after may have been meant for another button.
    [Fact]
    public async Task A_reason_on_a_card_counts_as_the_list_moving()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        _sindri.On(
            Waits.Rows,
            $$"""{"rows":[{{Asked("first")}},{"id":"decision:DEC-1","kind":"decision","label":"decision","subject":{"kind":"decision","id":"DEC-1"},"item":null,"title":"Push?","reason":"a session","repo":null,"urgency":"pulse","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":"Decide","actions":["Decide"],"cli":"x","highRisk":false}],"empty":null,"asOf":{{AsOf}}}""");
        _sindri.On(Answer("first"), Refusal, HttpStatusCode.Conflict);
        await _tab.Load();
        _tab.Cards[0].Reply = "Use 7411";
        await _tab.Cards[0].SendReply!.Run();

        await _tab.Cards[1].Choices[0].Send.Run();

        Assert.Equal(PhoneLabels.ListMoved, _tab.Refused.Text);
        Assert.DoesNotContain(Waits.Answer("DEC-1"), _sindri.Calls, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(""","ask":1""", ""","ask":2""")]
    [InlineData("", "")]
    public async Task A_question_that_changed_keeps_the_text_and_holds_Send_until_it_is_edited(string before, string after)
    {
        Waiting(Asked("first", before));
        _sindri.On(Answer("first"), "{}");
        await _tab.Load();
        _tab.Cards[0].Reply = "yes";

        // With no 'ask' (an older Sindri), another title is another question.
        Waiting(Asked("first", after, "Which host?"));
        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal(("yes", false, true), (card.Reply, card.Draft.CanSend, card.Draft.Changed));
        await card.SendReply!.Run();
        Assert.Empty(_sindri.Bodies);

        card.Reply = "yes, that one";
        Assert.Equal((true, false), (card.Draft.CanSend, card.Draft.Changed));
    }

    [Fact]
    public async Task A_question_that_changed_under_a_refused_answer_holds_Send_too()
    {
        Waiting(Asked("first", ""","ask":1"""));
        _sindri.On(Answer("first"), """{"title":"SND-HOME-018","detail":"gone"}""", HttpStatusCode.Conflict);
        await _tab.Load();
        _tab.Cards[0].Reply = "yes";
        var sending = _sindri.Hold(Answer("first"));
        var sent = _tab.Cards[0].SendReply!.Run();
        Waiting(Asked("first", ""","ask":2"""));
        sending.SetResult();
        await sent;

        var card = Assert.Single(_tab.Cards);
        Assert.Equal(("yes", false, "gone"), (card.Reply, card.Draft.CanSend, card.Why.Text));
    }

    [Theory]
    [InlineData(""","ask":1""")]
    [InlineData("")]
    public async Task The_same_question_read_again_keeps_Send_on(string fields)
    {
        Waiting(Asked("first", fields));
        await _tab.Load();
        _tab.Cards[0].Reply = "yes";

        Waiting(Asked("first", fields, reason: "a run still asks"));
        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal(("yes", true, false), (card.Reply, card.Draft.CanSend, card.Draft.Changed));
    }

    [Fact]
    public async Task A_sent_answer_leaves_no_text_for_the_next_question()
    {
        Waiting(Asked("first", ""","ask":1"""));
        _sindri.On(Answer("first"), """{"run":"nightly@3:12","node":"first","answer":"yes","answeredBy":"owner"}""");
        await _tab.Load();
        _tab.Cards[0].Reply = "yes";
        var sending = _sindri.Hold(Answer("first"));
        var sent = _tab.Cards[0].SendReply!.Run();
        Waiting(Asked("first", ""","ask":2"""));
        sending.SetResult();
        await sent;

        var card = Assert.Single(_tab.Cards);
        Assert.Equal((string.Empty, false), (card.Reply, card.Draft.Changed));
    }

    [Theory]
    [InlineData("""{"title":"SND-UI-003","detail":"nothing to read"}""")]
    [InlineData(null)]
    public async Task A_failure_that_is_not_Sindris_refusal_is_said_at_the_bottom(string? body)
    {
        Waiting(Asked("first"));
        if (body is not null)
        {
            _sindri.On(Answer("first"), body, HttpStatusCode.Conflict);
        }

        await _tab.Load();
        _tab.Cards[0].Reply = "Use 7411";

        await _tab.Cards[0].SendReply!.Run();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal((null, "Use 7411"), (card.Why.Text, card.Reply));
        Assert.NotNull(_tab.Refused.Text);
        _ = Assert.Single(_sindri.Calls, static c => c.StartsWith("POST ", StringComparison.Ordinal));
    }

    private static string Answer(string node) => $"POST /sindri/workflow-runs/nightly%403%3A12/nodes/{node}/answer";

    private static string Asked(string node, string fields = "", string title = "Which port?", string reason = "a run asks") =>
        $$"""{"id":"question:nightly@3:12:{{node}}","kind":"question","label":"workflow","subject":null,"item":null,"title":"{{title}}","reason":"{{reason}}","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"{{fields.Trim()}}}""";

    private void Waiting(params string[] rows) => _sindri.On(Waits.Rows, $$"""{"rows":[{{string.Join(',', rows)}}],"empty":null,"asOf":{{AsOf}}}""");
}
