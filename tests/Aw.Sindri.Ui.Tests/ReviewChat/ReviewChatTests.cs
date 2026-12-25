using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewChat;

/// <summary>The review chat (#5525 R3): a width that persists and resets, one agent per PR started through Sindri, citations in the input, an input that sends, and the ask to another board's agent.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewChatTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7474");
    private readonly FakeSindriApi _fake = new();
    private readonly FakeTerminalConnector _terminal = new() { StaysOpen = true };
    private readonly InMemoryPreferencesStore _store = new();
    private readonly Preferences _prefs;

    public ReviewChatTests()
    {
        _prefs = new Preferences(_store);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ReviewChatViewModel Chat()
    {
        var chat = new ReviewChatViewModel(_fake, _prefs, _terminal, () => "act0123456789abc");
        chat.Bind(_api, "acme/demo", 7, "https://github.com/acme/demo/pull/7", "Add retry budget");
        return chat;
    }

    private static async Task Eventually(Func<bool> done)
    {
        for (var i = 0; i < 250 && !done(); i++)
        {
            await Task.Delay(20, Token);
        }

        Assert.True(done());
    }

    [Fact]
    public void Citations_are_one_short_line_each()
    {
        Assert.Equal("[PR acme/api#7 \"Add retry budget\"]", ReviewCitations.Pull("acme/api", 7, "Add retry budget"));
        Assert.Equal("[file src/Sync.cs]", ReviewCitations.File("src/Sync.cs"));
        Assert.Equal("[src/Sync.cs:42 new `return x;`]", ReviewCitations.Line("src/Sync.cs", 42, "new", "return x;"));
        Assert.Equal("[comment by sam: \"Guard the null. Then retry.\"]", ReviewCitations.Comment("sam", "Guard the null.\nThen retry."));
        Assert.Equal("[check ci/build: failing]", ReviewCitations.Check("ci/build", "failing"));
        Assert.EndsWith("…\"]", ReviewCitations.Comment("sam", new string('x', 500)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_citation_lands_after_what_was_typed_with_a_space_between_and_one_after()
    {
        var chat = Chat();
        chat.Draft = "why is";

        chat.Cite("[file a.cs]");
        chat.Cite("[check ci: red]");

        Assert.Equal("why is [file a.cs] [check ci: red] ", chat.Draft);
    }

    [Fact]
    public async Task The_width_is_clamped_kept_on_commit_and_a_double_click_returns_it_to_the_default()
    {
        var chat = Chat();

        chat.DragWidth(9999);
        Assert.Equal(ReviewChatPrefs.MaxWidth, chat.Width);
        chat.DragWidth(10);
        Assert.Equal(ReviewChatPrefs.MinWidth, chat.Width);
        chat.DragWidth(500);
        chat.CommitWidth();
        await _prefs.Flush();

        var later = Chat();
        await later.LoadWidth(Token);
        Assert.Equal(500, later.Width);
        later.ResetWidth();
        await _prefs.Flush();
        Assert.Equal(ReviewChatPrefs.DefaultWidth, later.Width);
        Assert.Equal(ReviewChatPrefs.DefaultWidth, (await _prefs.Load(Token)).ReviewsChat?.Width);
    }

    [Fact]
    public async Task Start_makes_a_one_off_agent_in_the_profile_repo_with_the_pr_in_its_prompt_and_attaches()
    {
        var chat = Chat();

        await chat.Start(Token);

        Assert.Equal(ReviewChatState.Live, chat.State);
        var start = Assert.Single(_fake.Starts);
        Assert.Equal(("demo", "act0123456789abc", false), (start.Repo, start.ActId, start.Worktree));
        Assert.Contains("https://github.com/acme/demo/pull/7", start.Prompt, StringComparison.Ordinal);
        Assert.Contains("acme/demo#7", start.Prompt, StringComparison.Ordinal);
        await Eventually(() => _terminal.Connected.Count == 1);
        Assert.StartsWith("claude-code/sindri-act0123456789abc", _terminal.Connected[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opening_a_pr_starts_one_review_agent_per_head_and_it_posts_nothing()
    {
        var chat = Chat();

        await chat.AutoReview("abc1", "open", Token);
        await chat.AutoReview("abc1", "open", Token);
        var again = Chat();
        await again.AutoReview("abc1", "open", Token);

        Assert.Equal(2, _fake.Starts.Count);
        var first = _fake.Starts[0];
        Assert.Equal(first.ActId, _fake.Starts[1].ActId);   // the same head asks with the same id, so serve starts no second agent
        Assert.Contains("/review", first.Prompt, StringComparison.Ordinal);
        Assert.Contains("Post nothing to GitHub", first.Prompt, StringComparison.Ordinal);

        await chat.AutoReview("def2", "open", Token);

        Assert.Equal(3, _fake.Starts.Count);
        Assert.NotEqual(first.ActId, _fake.Starts[2].ActId);
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("merged")]
    public async Task A_pr_that_is_not_open_starts_no_agent(string state)
    {
        await Chat().AutoReview("abc1", state, Token);

        Assert.Empty(_fake.Starts);
    }

    [Fact]
    public void Findings_show_with_their_place_and_an_older_review_says_so()
    {
        var chat = Chat();

        chat.ShowFindings(new ReviewFindingsView("abc1", [new ReviewFindingView("blocking", "src/Sync.cs", 42, "Retries forever", "Cap the retries.")]), "def2");

        var row = Assert.Single(chat.Findings);
        Assert.Equal(("blocking · src/Sync.cs:42", "Retries forever", "Cap the retries."), (row.Heading, row.Summary, row.Body));
        Assert.Equal(Labels.ReviewFindingsOlder, chat.FindingsNote);
    }

    [Fact]
    public async Task Start_says_so_when_the_pr_repo_is_not_in_the_profile()
    {
        var chat = new ReviewChatViewModel(_fake, _prefs, _terminal, () => "act0123456789abc");
        chat.Bind(_api, "acme/other-repo", 3, "https://github.com/acme/other-repo/pull/3", "T");

        await chat.Start(Token);

        Assert.Equal(ReviewChatState.Failed, chat.State);
        Assert.Contains("acme/other-repo", chat.StatusText, StringComparison.Ordinal);
        Assert.Empty(_fake.Starts);
    }

    [Fact]
    public async Task A_retry_keeps_counting_the_minute_of_cant_tell_yet()
    {
        _terminal.Script = [];
        _terminal.EndsWith = 4017;
        _terminal.StaysOpen = false;
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var chat = new ReviewChatViewModel(_fake, _prefs, _terminal, () => "act0123456789abc", clock);
        chat.Bind(_api, "acme/demo", 7, "https://github.com/acme/demo/pull/7", "Add retry budget");
        await chat.Start(Token);
        await Eventually(() => chat.Terminal.State == ViewModels.Agents.TerminalState.CantTell);

        clock.Advance(TimeSpan.FromSeconds(61));
        chat.Terminal.RetryNow();

        await Eventually(() => chat.Terminal.CardReason.StartsWith("Still no answer after a minute", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Send_pastes_the_text_with_its_citation_then_presses_Enter_and_empties_the_box()
    {
        var chat = Chat();
        await chat.Start(Token);
        chat.Draft = "is this safe?";
        chat.Cite("[src/Sync.cs:42 new `return x;`]");

        await chat.Send(Token);

        Assert.Equal(string.Empty, chat.Draft);
        await Eventually(() => _terminal.Sent.Any(static m => m.Contains("Enter", StringComparison.Ordinal)));
        Assert.Contains(_terminal.Sent, static m => m.Contains("is this safe?", StringComparison.Ordinal) && m.Contains("src/Sync.cs:42", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Binding_the_same_pr_again_keeps_the_session_and_another_pr_gets_its_own_chat()
    {
        var chat = Chat();
        await chat.Start(Token);

        chat.Bind(_api, "acme/demo", 7, "https://github.com/acme/demo/pull/7", "Add retry budget");
        Assert.Equal(ReviewChatState.Live, chat.State);
        chat.Bind(_api, "acme/demo", 8, "https://github.com/acme/demo/pull/8", "Other");
        Assert.Equal(ReviewChatState.Idle, chat.State);
        chat.Bind(_api, "acme/demo", 7, "https://github.com/acme/demo/pull/7", "Add retry budget");
        Assert.Equal(ReviewChatState.Live, chat.State);
        _ = Assert.Single(_fake.Starts);
    }

    [Fact]
    public async Task The_ask_lists_the_live_agents_of_every_board_and_pastes_the_question_into_the_picked_one()
    {
        _fake.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd-1", "Payments", ["Todo", "Doing"]),
            [new BoardCardView(new BoardCardRowView("crd-1", "Doing", "Retry budget"), Sessions: ["claude-code/sess-77"]), new BoardCardView(new BoardCardRowView("crd-2", "Todo", "No agent yet"))],
            PrOnly: [],
            LeftBehind: 0));
        var chat = Chat();

        await chat.ToggleAsk(Token);

        var target = Assert.Single(chat.AskTargets);
        Assert.Equal(("claude-code", "sess-77", "Payments / Retry budget"), (target.Provider, target.Id, target.Name));
        chat.SelectedAsk = target;
        chat.AskText = "Does the retry budget cap at 5?";
        Assert.True(chat.CanAsk);

        await chat.Ask(Token);

        await Eventually(() => _terminal.Connected.Contains("claude-code/sess-77", StringComparer.Ordinal));
        await Eventually(() => _terminal.Sent.Any(static m => m.Contains("retry budget cap", StringComparison.Ordinal)));
        Assert.Equal(string.Empty, chat.AskText);
        Assert.Contains("Payments / Retry budget", chat.AskStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_ask_says_so_when_no_board_has_a_live_agent()
    {
        _fake.SeedBoards(new ComposedBoardView(new BoardRowView("brd-1", "Payments", ["Todo"]), [new BoardCardView(new BoardCardRowView("crd-2", "Todo", "No agent yet"))], PrOnly: [], LeftBehind: 0));
        var chat = Chat();

        await chat.ToggleAsk(Token);

        Assert.Empty(chat.AskTargets);
        Assert.Equal(Labels.ReviewAskNone, chat.AskStatus);
    }
}
