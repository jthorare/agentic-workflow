using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;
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
        var chat = new ReviewChatViewModel(_fake, _prefs, _terminal, () => "act0123456789abc", new Microsoft.Extensions.Time.Testing.FakeTimeProvider());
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

    // Run both sends on the UI thread so ready cannot drain the queue halfway through a paste and Enter.
    private Task WatchForEnter(params string[] script)
    {
        if (script.Length == 0)
        {
            script = ["""{"t":"ready","v":1}"""];
        }

        _terminal.Script = script;
        var enter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _terminal.BeforeSend = message =>
        {
            if (string.Equals(message, TerminalSocketMessages.Key("Enter"), StringComparison.Ordinal))
            {
                _ = enter.TrySetResult();
            }

            return Task.CompletedTask;
        };
        return enter.Task;
    }

    [Fact]
    public Task Send_pastes_the_text_with_its_citation_then_presses_Enter_and_empties_the_box() => UiThread.Run(async () =>
    {
        var enter = WatchForEnter();
        using var chat = Chat();
        await chat.Start(Token);
        // Start returns while the socket is connecting. Keys queued before ready expire after one second.
        await Eventually(() => chat.Terminal.State == ViewModels.Agents.TerminalState.Attached);
        chat.Draft = "is this safe?";
        chat.Cite("[src/Sync.cs:42 new `return x;`]");

        await chat.Send(Token);

        Assert.Equal(string.Empty, chat.Draft);
        await enter.WaitAsync(TimeSpan.FromSeconds(5), chat.Terminal.Clock, Token);
        Assert.Equal([TerminalSocketMessages.Paste("is this safe? [src/Sync.cs:42 new `return x;`]"), TerminalSocketMessages.Key("Enter")], _terminal.Sent);
    }, Token);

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
    public Task The_ask_lists_the_live_agents_of_every_board_and_pastes_the_question_into_the_picked_one() => UiThread.Run(async () =>
    {
        _fake.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd-1", "Payments", ["Todo", "Doing"]),
            [new BoardCardView(new BoardCardRowView("crd-1", "Doing", "Retry budget"), Sessions: ["claude-code/sess-77"]), new BoardCardView(new BoardCardRowView("crd-2", "Todo", "No agent yet"))],
            PrOnly: [],
            LeftBehind: 0));

        // Hold ready until both the paste and Enter are queued. Runner load must not age out either key.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enter = WatchForEnter("""{"t":"ping"}""", """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""");
        _terminal.AfterMessage = _ => release.Task.WaitAsync(Token);
        using var chat = Chat();

        await chat.ToggleAsk(Token);

        var target = Assert.Single(chat.AskTargets);
        Assert.Equal(("claude-code", "sess-77", "Payments / Retry budget"), (target.Provider, target.Id, target.Name));
        chat.SelectedAsk = target;
        const string Question = "Does the retry budget cap at 5?";
        chat.AskText = Question;
        Assert.True(chat.CanAsk);

        await chat.Ask(Token);

        Assert.Equal("claude-code/sess-77", Assert.Single(_terminal.Connected));
        release.SetResult();
        await enter.WaitAsync(TimeSpan.FromSeconds(5), chat.Terminal.Clock, Token);
        Assert.Equal([TerminalSocketMessages.Pong(), TerminalSocketMessages.Paste(Question), TerminalSocketMessages.Key("Enter")], _terminal.Sent);
        Assert.Equal(string.Empty, chat.AskText);
        Assert.Contains("Payments / Retry budget", chat.AskStatus, StringComparison.Ordinal);
    }, Token);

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
