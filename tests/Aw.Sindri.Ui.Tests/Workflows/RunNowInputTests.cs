using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>Issue 6397: Run now asks for what the workflow reads from its payload before it starts it.</summary>
[Lane(TestLane.Unit)]
public sealed class RunNowInputTests : IDisposable
{
    private readonly InlineUiContext _ui = new();
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _ui.Dispose();

    [Fact]
    public async Task A_workflow_that_reads_nothing_starts_at_once()
    {
        var page = await OnRuns([], whole: false);

        await page.RunNow(Token);

        Assert.Null(page.RunInput);
        Assert.Equal([(Slug, null)], _f.Server.StartedWorkflowPayloads);
    }

    [Fact]
    public async Task A_workflow_that_reads_only_the_card_asks_for_a_card_and_sends_its_id()
    {
        var page = await OnRuns(["cardId"], whole: false);

        await page.RunNow(Token);
        var form = page.RunInput!;
        Assert.Empty(_f.Server.StartedWorkflows);
        Assert.Equal((true, false, false), (form.HasCardPicker, form.HasJson, form.CanStart));
        form.SelectedCard = Assert.Single(form.Cards);
        await page.StartWithInput(Token);

        Assert.Equal([(Slug, (string?)"""{"cardId":"crd_1"}""")], _f.Server.StartedWorkflowPayloads);
        Assert.Null(page.RunInput);
    }

    [Fact]
    public async Task The_other_names_fill_the_field_and_the_card_goes_in_by_itself()
    {
        var page = await OnRuns(["cardId", "revision"], whole: true);

        await page.RunNow(Token);
        var form = page.RunInput!;

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"revision":""}"""), JsonNode.Parse(form.Json)));
        Assert.Equal("The workflow may read more than these names.", form.NoteText);
        Assert.Equal("Still empty: revision", form.MissingText);
        form.SelectedCard = form.Cards[0];
        form.Json = """{"revision":"r1","spec":"text"}""";
        Assert.Equal(string.Empty, form.MissingText);
        await page.StartWithInput(Token);

        var sent = JsonNode.Parse(Assert.Single(_f.Server.StartedWorkflowPayloads).Payload!);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"revision":"r1","spec":"text","cardId":"crd_1"}"""), sent));
    }

    [Fact]
    public async Task A_name_that_holds_an_object_starts_as_null()
    {
        var page = await OnRuns(["pr", "title"], whole: false, spec: "{{trigger.payload.pr.number}} {{trigger.payload.title}}");

        await page.RunNow(Token);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"pr":null,"title":""}"""), JsonNode.Parse(page.RunInput!.Json)));
    }

    [Fact]
    public async Task Text_that_is_no_json_object_is_not_sent()
    {
        var page = await OnRuns(["title"], whole: false);
        await page.RunNow(Token);
        page.RunInput!.Json = "[1]";

        await page.StartWithInput(Token);

        Assert.False(page.RunInput.CanStart);
        Assert.Equal("Write one JSON object.", page.RunInput.ErrorText);
        Assert.Empty(_f.Server.StartedWorkflows);
    }

    [Fact]
    public async Task A_key_written_twice_shows_a_message_and_starts_nothing()
    {
        var page = await OnRuns(["title"], whole: false);
        await page.RunNow(Token);
        page.RunInput!.Json = """{"title":"a","title":"b"}""";

        Assert.False(page.RunInput.CanStart);
        Assert.Equal("Write one JSON object.", page.RunInput.ErrorText);
        await page.StartWithInput(Token);
        Assert.Empty(_f.Server.StartedWorkflows);
    }

    [Fact]
    public async Task A_refused_start_keeps_what_was_typed()
    {
        _f.Server.StartWorkflowRunAnswer = RouteAnswer.Problem("workflows-slug-runs", "not-active");
        var page = await OnRuns(["title"], whole: false);
        await page.RunNow(Token);
        page.RunInput!.Json = """{"title":"kept"}""";

        await page.StartWithInput(Token);

        Assert.Equal("""{"title":"kept"}""", page.RunInput?.Json);
    }

    [Theory]
    [InlineData("queued", false)]
    [InlineData("skipped", true)]
    public async Task A_queued_start_closes_the_form_and_a_skipped_one_keeps_it(string status, bool open)
    {
        _f.Server.StartWorkflowRunAnswer = new RouteAnswer(HttpStatusCode.OK, "{\"run\":\"wfr_1\",\"status\":\"" + status + "\",\"reason\":null}");
        _f.ServeRuns("list-empty");   // with a live run on the list, a skipped start opens that run and leaves this page
        var page = await OnRuns(["title"], whole: false);
        await page.RunNow(Token);

        await page.StartWithInput(Token);

        Assert.Equal(open, page.HasRunInput);
        Assert.Equal(open ? Labels.WfRunSkipped(reason: null) : Labels.WfRunQueued(reason: null), page.Runs.NoticeText);
    }

    [Fact]
    public async Task Run_now_while_the_form_is_open_keeps_what_was_typed()
    {
        var page = await OnRuns(["title"], whole: false);
        await page.RunNow(Token);
        var form = page.RunInput!;
        form.Json = """{"title":"kept"}""";

        await page.RunNow(Token);

        Assert.Same(form, page.RunInput);
    }

    [Fact]
    public async Task Cancel_closes_the_form_and_starts_nothing()
    {
        var page = await OnRuns(["title"], whole: false);
        await page.RunNow(Token);

        page.CloseRunInput();

        Assert.Null(page.RunInput);
        Assert.Empty(_f.Server.StartedWorkflows);
    }

    private async Task<WorkflowsPageViewModel> OnRuns(string[] names, bool whole, string? spec = null)
    {
        var shown = Golden("workflows-slug", "found");
        shown["payloadReads"] = new JsonObject { ["names"] = new JsonArray([.. names.Select(static n => JsonValue.Create(n))]), ["whole"] = whole };
        if (spec is not null)
        {
            shown["spec"]!["description"] = spec;
        }

        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, shown.ToJsonString());
        _f.Server.SeedBoards(new ComposedBoardView(new BoardRowView("brd-1", "Work", ["Todo"]),
            [new BoardCardView(new BoardCardRowView("crd_1", "Todo", "Ship it", "GH-34"))], PrOnly: [], LeftBehind: 0));
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        return page;
    }
}
