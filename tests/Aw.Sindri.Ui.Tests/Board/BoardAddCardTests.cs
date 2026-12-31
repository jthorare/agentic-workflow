using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>One pasted message makes a card, and "Add and start" starts its agent on that card (issue 6774, F23).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardAddCardTests
{
    private const string Message = "Fix the gate\r\nIt says no twice.\n\nSee the log.";

    private const string Added = "The owner added to the card's notes. Read the card and go on.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_new_card_in_a_long_column_is_scrolled_into_view() => OnBoard(async (window, hub) =>
    {
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "Fix the gate", column);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => InView(window));
    }, more: 40);

    private static bool InView(Window window) =>
        window.GetVisualDescendants().OfType<Border>()
            .FirstOrDefault(static b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel vm && string.Equals(vm.Title, "Fix the gate", StringComparison.Ordinal)) is { } face
        && face.TranslatePoint(new Point(0, face.Bounds.Height), window) is { Y: > 0 } bottom
        && bottom.Y <= window.Height;

    [Fact]
    public Task The_first_line_is_the_title_and_the_rest_the_notes() => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, Message);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => _server.DetailSaves.Count == 1);

        Assert.Equal("Fix the gate", Assert.Single(_server.AddedCards).Title);
        Assert.Equal("It says no twice.\n\nSee the log.", _server.DetailSaves[0].Notes);
        Assert.Empty(_server.Woken);
    });

    // issue 7036: the server makes the issue's card only of a title that is nothing but the link
    [Theory]
    [InlineData("https://github.com/acme/app/issues/12 Change only the read.", "https://github.com/acme/app/issues/12", "Change only the read.")]
    [InlineData("https://github.com/Acme/App/issues/12/  Change only the read.\nNot the rule.", "https://github.com/Acme/App/issues/12/", "Change only the read.\nNot the rule.")]
    [InlineData("https://github.com/acme/app/issues/12 Change only the read.\r\n\r\nNot  the rule.", "https://github.com/acme/app/issues/12", "Change only the read.\n\nNot  the rule.")]
    [InlineData("https://linear.app/acme/issue/AW-12/fix-the-login Change only the read.", "https://linear.app/acme/issue/AW-12/fix-the-login", "Change only the read.")]
    public Task A_text_that_begins_with_an_issue_link_is_that_issue_and_the_rest_its_notes(string text, string title, string notes) => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, text);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(title, Assert.Single(_server.AddedCards).Title);
        Assert.Equal(notes, Assert.Single(_server.DetailSaves).Notes);
    });

    // issue 7070: the title is the issue's bare link, and the notes keep the full one, because it names the comment
    [Theory]
    [InlineData("https://github.com/acme/app/issues/12#issuecomment-345 Change only the read.", "https://github.com/acme/app/issues/12")]
    [InlineData("https://github.com/acme/app/issues/12?notification=1#issuecomment-345\nChange only the read.", "https://github.com/acme/app/issues/12")]
    [InlineData("https://github.com/acme/app/issues/12#issuecomment-345", "https://github.com/acme/app/issues/12")]
    [InlineData("https://linear.app/acme/issue/AW-12/fix-the-login#comment-1a2b Change only the read.", "https://linear.app/acme/issue/AW-12/fix-the-login")]
    [InlineData("https://linear.app/acme/issue/AW-12#comment-1a2b", "https://linear.app/acme/issue/AW-12")]
    public Task An_issue_link_with_a_comment_anchor_or_a_query_is_that_issue_and_stays_whole_in_the_notes(string text, string title) => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, text);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(title, Assert.Single(_server.AddedCards).Title);
        Assert.Equal(text, Assert.Single(_server.DetailSaves).Notes);
    });

    [Fact]
    public Task An_issue_link_and_a_sentence_added_without_a_start_is_the_same_card_and_notes() => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, "https://github.com/acme/app/issues/12 Change only the read.");

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => !hub.Columns[0].IsAddingCard);

        Assert.Equal("https://github.com/acme/app/issues/12", Assert.Single(_server.AddedCards).Title);
        Assert.Equal("Change only the read.", Assert.Single(_server.DetailSaves).Notes);
        Assert.Empty(_server.Woken);
    });

    [Fact]
    public Task A_sentence_after_the_link_of_a_card_that_is_there_goes_under_its_notes_and_its_agent_is_told() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: "mine");
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "https://github.com/acme/app/issues/12 Change only the read.", column);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal("mine\n\nChange only the read.", Assert.Single(_server.DetailSaves).Notes);
        Assert.Equal(Added, _server.Woken[0].Text);
    });

    [Fact]
    public Task A_card_that_no_server_stored_still_shows_its_notes() => OnBoard(async (window, hub) =>
    {
        _server.BoardWriteError = SindriUiErrors.BadStatus.With("/sindri/board-cards answered 404");
        _ = Draft(window, hub, "https://github.com/acme/app/issues/12 Change only the read.");

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => !hub.Columns[0].IsAddingCard);

        var card = hub.Columns[0].All.Single(static c => string.Equals(c.Title, "https://github.com/acme/app/issues/12", StringComparison.Ordinal));
        Assert.Equal("Change only the read.", card.Notes);
    });

    [Fact]
    public Task A_long_sentence_after_an_issue_link_is_whole_in_the_notes_without_the_link() => OnBoard(async (window, hub) =>
    {
        const string Link = "https://github.com/acme/app/issues/12";
        var sentence = string.Join(' ', Enumerable.Repeat("gate", 80));
        _ = Draft(window, hub, Link + " " + sentence);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal((Link, sentence), (Assert.Single(_server.AddedCards).Title, Assert.Single(_server.DetailSaves).Notes));
    });

    [Theory]
    [InlineData("Look at https://github.com/acme/app/issues/12 again")]
    [InlineData("https://github.com/acme/lib/issues/12 Change only the read.")]
    [InlineData("https://github.com/acme/lib/issues/12#issuecomment-345 Change only the read.")]
    [InlineData("https://github.com/acme/app/pull/12 Change only the read.")]
    [InlineData("https://github.com/acme/app/issues/12")]
    public Task Any_other_line_with_a_link_stays_the_title(string text) => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, text);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(text, Assert.Single(_server.AddedCards).Title);
        Assert.Empty(_server.DetailSaves);
    });

    [Fact]
    public Task Shift_and_Enter_makes_a_new_line_and_adds_nothing() => OnBoard((window, hub) =>
    {
        var box = Draft(window, hub, "Fix the gate");
        box.CaretIndex = box.Text!.Length;

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        Settle(window);

        Assert.Empty(_server.AddedCards);
        Assert.Contains('\n', box.Text);
        return Task.CompletedTask;
    });

    // the server puts the card's title and notes into the first message of its agent, so the Start carries no text (CardOpening.Of)
    [Theory]
    [InlineData("button")]
    [InlineData("control")]
    [InlineData("meta")]
    public Task Add_and_start_writes_the_notes_then_starts_one_agent(string how) => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, Message);

        if (string.Equals(how, "button", StringComparison.Ordinal))
        {
            AddAndStart(window);
        }
        else
        {
            window.KeyPressQwerty(PhysicalKey.Enter, string.Equals(how, "meta", StringComparison.Ordinal) ? RawInputModifiers.Meta : RawInputModifiers.Control);
        }

        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal((string.Empty, "owner"), (_server.Woken[0].Text, _server.Woken[0].Source));
        Assert.Equal("It says no twice.\n\nSee the log.", Assert.Single(_server.DetailSaves).Notes);
        Assert.Equal(_server.Woken[0].Card, hub.SelectedCard?.Id);
    });

    [Fact]
    public Task A_long_message_with_tabs_lives_in_the_notes() => OnBoard(async (window, hub) =>
    {
        var rest = "a\tb " + new string('x', 5_000);
        _ = Draft(window, hub, "Fix the gate\n" + rest);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(rest, _server.DetailSaves[0].Notes);
        Assert.Equal(string.Empty, _server.Woken[0].Text);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_pasted_key_puts_its_lines_under_the_notes_the_card_has(bool start) => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: "mine");
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        if (start)
        {
            AddAndStart(window);
        }
        else
        {
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }

        await Until(window, () => !column.IsAddingCard && _server.Woken.Count == (start ? 1 : 0));

        var added = Assert.Single(_server.AddedCards);
        Assert.Equal(("AW-12", true), (added.Title, added.TitleMayNameIssue));
        Assert.Equal("mine\n\nplease look", Assert.Single(_server.DetailSaves).Notes);
        Assert.All(_server.Woken, static w => Assert.Equal(Added, w.Text));
    });

    [Fact]
    public Task Lines_that_do_not_fit_under_the_notes_write_nothing_and_stay() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: new string('m', 7_000));
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        var text = "AW-12\n" + new string('x', 2_000);
        var box = Draft(window, hub, text, column);

        AddAndStart(window);
        await Until(window, () => Line(window).Length > 0);

        Assert.Empty(_server.DetailSaves);
        Assert.Empty(_server.Woken);
        Assert.Equal((true, text), (column.IsAddingCard, box.Text));
        Assert.Contains("over 8,000", Line(window), StringComparison.Ordinal);
    });

    [Fact]
    public Task Notes_that_are_not_saved_start_nothing_and_the_next_press_adds_no_second_card() => OnBoard(async (window, hub) =>
    {
        _server.DetailsError = new Error("SND-BOARD-001", ErrorKind.Conflict, "busy");
        var column = hub.Columns[0];
        var box = Draft(window, hub, Message);

        AddAndStart(window);
        await Until(window, () => Line(window).Length > 0);
        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Empty(_server.Woken);
        Assert.Equal((true, Message), (column.IsAddingCard, box.Text));
        Assert.StartsWith("Couldn't add the notes.", Line(window), StringComparison.Ordinal);
        Assert.EndsWith("Nothing was started.", Line(window), StringComparison.Ordinal);

        _server.DetailsError = null;
        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        _ = Assert.Single(_server.AddedCards);
        Assert.Equal((false, string.Empty), (column.IsAddingCard, Line(window)));
    });

    [Fact]
    public Task A_newer_board_read_in_flight_does_not_lose_the_start() => OnBoard(async (window, hub) =>
    {
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        _server.HoldBoardCall("list", first.Task);
        var listed = Lists();
        _ = Draft(window, hub, Message);
        AddAndStart(window);
        await Until(window, () => Lists() > listed);
        _server.HoldBoardCall("list", second.Task);
        var newer = hub.Refresh(_url, Token);

        first.SetResult();
        await Until(window, () => _server.Woken.Count == 1);
        second.SetResult();
        await newer;

        int Lists() => _server.BoardCallLog.Count(static c => string.Equals(c, "list", StringComparison.Ordinal));
    });

    // a linked session may be running or long ended, and the server tells them apart: it types to the one and resumes the other
    [Theory]
    [InlineData(0, "started")]
    [InlineData(1, "resumed")]
    [InlineData(1, "queued")]
    public Task A_card_that_is_there_gets_one_wake_that_says_to_read_the_notes(int sessions, string outcome) => OnBoard(
        async (window, hub) =>
        {
            _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
            _server.Wake = body => Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, outcome, "claude-code/snd-1"));
            var column = hub.Columns.First(static c => c.Cards.Count > 0);
            _ = Draft(window, hub, "AW-12\nplease look", column);

            AddAndStart(window);
            await Until(window, () => _server.Woken.Count == 1 && hub.SelectedCard is { CanStart: true });

            Assert.Equal("please look", Assert.Single(_server.DetailSaves).Notes);
            Assert.Equal(Added, Assert.Single(_server.Woken).Text);
        },
        BoardSamples.Card("crd_1", "To Do", "Plan the route", sessions: sessions));

    [Fact]
    public Task A_key_with_no_new_lines_starts_the_card_with_no_text() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12", column);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(string.Empty, _server.Woken[0].Text);
    });

    [Fact]
    public Task A_refused_wake_says_why_and_nothing_is_sent_later() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-BOARD-021", ErrorKind.Conflict, "the seat is taken"));
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        AddAndStart(window);
        await Until(window, () => hub.SelectedCard is { CanStart: true, HasNote: true });
        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Contains("The seat is taken", hub.SelectedCard!.NoteText, StringComparison.Ordinal);
        _ = Assert.Single(_server.Woken);
    });

    // the text of this start is listed under the terminal while it waits; a second copy of "waiting" in the Start line would stay after it went in
    [Theory]
    [InlineData("queued", "")]
    [InlineData("resumed", "Agent started.")]
    public Task The_start_line_does_not_keep_saying_that_the_message_waits(string outcome, string line) => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
        _server.Wake = body => Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, outcome, Session: null, Note: "Your message is waiting and goes in when the agent takes it."));
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(Occupant: "mate", State: "working", Route: "wake") };
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1 && hub.SelectedCard is { CanStart: true });

        await Until(window, () => !string.Equals(hub.SelectedCard!.StartResult, "Starting agent…", StringComparison.Ordinal));
        Assert.Equal(line, hub.SelectedCard!.StartResult);
    });

    [Fact]
    public Task The_add_box_of_a_full_column_shows_its_whole_button_above_the_scrollbar() => OnBoard(
        (window, hub) =>
        {
            var column = hub.Columns.First(static c => c.Cards.Count > 0);
            var box = Draft(window, hub, string.Empty, column);
            AssertButtonShows(window, box);

            box.Text = "Fix the oven timer\nIt stops at nine minutes.\n\nSee the log.\nfive\nsix\nseven";
            Settle(window);
            AssertButtonShows(window, box);
            return Task.CompletedTask;
        },
        more: 6,
        height: 500,
        width: 900);

    [Fact]
    public Task The_add_box_shows_its_button_again_when_it_is_opened_a_second_time() => OnBoard(
        (window, hub) =>
        {
            var column = hub.Columns.First(static c => c.Cards.Count > 0);
            _ = Draft(window, hub, string.Empty, column);
            column.CancelAddCard();
            Settle(window);

            AssertButtonShows(window, Draft(window, hub, string.Empty, column));
            return Task.CompletedTask;
        },
        more: 6,
        height: 500,
        width: 900);

    // a text that is queued stays unsaid, but the server's other news still reaches the person
    [Fact]
    public Task The_start_line_keeps_what_the_server_says_besides_the_waiting() => OnBoard(async (window, hub) =>
    {
        const string News = "The earlier conversation of the card's agent can't be continued, so a new agent started.";
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
        _server.Wake = static body => Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, "queued", Note: "Your message is waiting and goes in when the agent takes it. " + News));
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1 && hub.SelectedCard is { CanStart: true });

        Assert.Equal(News, hub.SelectedCard!.StartResult);
    });

    private static void AssertButtonShows(Window window, TextBox box)
    {
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Add and start", StringComparison.Ordinal));
        var column = box.FindAncestorOfType<ScrollViewer>()!;
        var bar = window.GetVisualDescendants().OfType<ScrollViewer>().Single(static v => string.Equals(v.Name, "BoardScroll", StringComparison.Ordinal))
            .GetVisualDescendants().OfType<ScrollBar>().First(static b => b.Orientation == Orientation.Horizontal && b.IsEffectivelyVisible);
        var bottom = button.TranslatePoint(new Point(0, button.Bounds.Height), window)!.Value.Y;

        Assert.True(box.TranslatePoint(default, window)!.Value.Y >= column.TranslatePoint(default, window)!.Value.Y, "the box starts above its column");
        Assert.True(bottom <= bar.TranslatePoint(default, window)!.Value.Y, "the button ends under the scrollbar or below it");
    }

    [Fact]
    public Task A_long_first_line_is_cut_at_a_word_and_stays_whole_in_the_notes() => OnBoard(async (window, hub) =>
    {
        var line = string.Join(' ', Enumerable.Repeat("gate", 80));
        _ = Draft(window, hub, line);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => _server.DetailSaves.Count == 1);

        var title = Assert.Single(_server.AddedCards).Title;
        Assert.InRange(title.Length, 200, 300);
        Assert.EndsWith(" gate", title, StringComparison.Ordinal);
        Assert.Equal(line, _server.DetailSaves[0].Notes);
    });

    [Fact]
    public Task A_message_too_long_for_the_notes_adds_nothing_and_stays() => OnBoard((window, hub) =>
    {
        var text = "Fix the gate\n" + new string('x', 9_000);
        var box = Draft(window, hub, text);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        Assert.Empty(_server.AddedCards);
        Assert.Equal(text, box.Text);
        Assert.Contains("8,000", Line(window), StringComparison.Ordinal);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_long_column_shows_Add_card_without_scrolling() => OnBoard((window, _) =>
    {
        var button = window.GetVisualDescendants().OfType<Button>().First(
            static b => b.IsEffectivelyVisible && b.Classes.Contains("board-add-card") && b.DataContext is BoardColumnViewModel { Cards.Count: > 0 });
        var bottom = button.TranslatePoint(new Point(0, button.Bounds.Height), window)!.Value.Y;
        Assert.True(bottom <= window.Height);
        return Task.CompletedTask;
    }, more: 40);

    private static TextBox Draft(Window window, BoardHubViewModel hub, string text, BoardColumnViewModel? column = null)
    {
        var into = column ?? hub.Columns[0];
        into.BeginAddCard();
        Settle(window);
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && ReferenceEquals(b.DataContext, into));
        box.Text = text;
        _ = box.Focus();
        Settle(window);
        return box;
    }

    // what the column says under its add box
    private static string Line(Window window) =>
        string.Concat(window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && string.Equals(t.Name, "BoardAddCardProblem", StringComparison.Ordinal)).Select(static t => t.Text));

    private static void AddAndStart(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Add and start", StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, BoardCardView? card = null, int more = 0, int height = 800, int width = 1400) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardAddCardTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([card ?? BoardSamples.Card("crd_1", "To Do", "Plan the route"), .. Enumerable.Range(2, more).Select(static n => BoardSamples.Card(string.Create(CultureInfo.InvariantCulture, $"crd_{n}"), "To Do", "Another card"))], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = width, Height = height };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static async Task Until(Window window, Func<bool> done)
    {
        for (var tries = 0; tries < 100 && !done(); tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.True(done());
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
