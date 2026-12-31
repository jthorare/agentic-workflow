using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card with a live terminal shows the terminal and no second chat under it (issue 5956).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardTerminalOnlyTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_live_terminal_has_nothing_under_it_and_a_click_is_enough_to_type() => OnPanel(Live, Reply("terminal"), "card-panel-terminal", async (window, panel, connector) =>
    {
        Assert.False(Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
        Assert.DoesNotContain(panel.GetVisualDescendants().OfType<Control>(), static c => string.Equals(c.Name, "DetailLastMessage", StringComparison.Ordinal));
        Assert.Equal("Terminal", Named<Button>(panel, "DetailChatTabButton").Content);

        var middle = panel.ChatTerminal.TranslatePoint(new Point(panel.ChatTerminal.Bounds.Width / 2, panel.ChatTerminal.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("ChatTerminal is not laid out");
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("q");
        for (var tries = 0; tries < 100 && !connector.Sent.Any(static m => m.Contains("\"q\"", StringComparison.Ordinal)); tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.Contains(connector.Sent, static m => m.Contains("\"q\"", StringComparison.Ordinal));
    });

    [Fact]
    public Task A_question_with_no_terminal_keeps_its_choices_and_answer_box() => OnPanel(Quiet, Reply("question", freeText: true), "card-panel-question", static (_, panel, _) =>
    {
        Assert.True(Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
        Assert.True(Named<TextBox>(panel, "DetailReplyBox").IsEffectivelyVisible);
        Assert.Equal(2, Named<ItemsControl>(panel, "DetailReplyChoices").ItemCount);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public Task Beside_a_live_terminal_only_a_question_the_terminal_cannot_answer_keeps_the_box(bool inTerminal, bool shown) =>
        OnPanel(Live, Reply("question", inTerminal: inTerminal), frame: null, (_, panel, _) =>
        {
            Assert.Equal(shown, Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
            return Task.CompletedTask;
        });

    [Fact]
    public Task A_terminal_whose_agent_exited_no_longer_hides_the_answer_box_and_the_history() =>
        OnPanel(Live, Reply("question", inTerminal: true), frame: null, static (window, panel, _) =>
        {
            Assert.False(Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
            var hub = Assert.IsType<BoardHubViewModel>(panel.DataContext);

            hub.DetailTerminal.SessionEnded();
            Settle(window);

            Assert.Equal((true, true), (Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible, hub.HasReplyHistory));
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(false, "card-reply-waiting-before")]
    [InlineData(true, "card-reply-waiting")]
    public Task A_waiting_reply_shows_under_a_live_terminal_with_a_way_to_take_it_back(bool waiting, string frame)
    {
        var reply = Reply("terminal");
        if (waiting)
        {
            const string note = "Your message is waiting and goes in when the agent takes it.";
            reply = reply with
            {
                Reply = reply.Reply! with
                {
                    Waiting = [new CardReplyWaitingView("id-1", note, "run the checks again", "owner"), new CardReplyWaitingView("id-2", note, "then update the description", "phone")],
                },
            };
        }

        return OnPanel(Live, reply, frame, (_, panel, _) =>
        {
            Assert.Equal(waiting, panel.GetVisualDescendants().OfType<ItemsControl>().Any(static c => string.Equals(c.Name, "DetailReplyWaiting", StringComparison.Ordinal) && c.IsEffectivelyVisible));
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(false, "card-reply-stopped-before")]
    [InlineData(true, "card-reply-stopped")]
    public Task A_stopped_agent_that_can_come_back_takes_a_reply(bool canWait, string frame)
    {
        var reply = Reply("terminal") with { Reply = new CardReplyStateView("unavailable", Target: canWait ? "tok-w" : null, Reason: "No agent of this card is running.", CanWait: canWait) };

        return OnPanel(Quiet, reply, frame, (window, panel, _) =>
        {
            var hub = Assert.IsType<BoardHubViewModel>(panel.DataContext);
            hub.ReplyDraft = "carry on with the fix";
            Settle(window);

            Assert.Equal(canWait, Named<Button>(panel, "DetailReplySend").IsEffectivelyEnabled);
            if (canWait)
            {
                FrameFile.Save(window, frame);
            }

            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(true, "card-reply-uncertain")]
    [InlineData(false, "card-reply-uncertain-no-terminal")]
    public Task An_uncertain_send_can_be_released_and_no_box_opens_under_a_live_terminal(bool live, string frame)
    {
        var reply = Reply("terminal") with
        {
            Reply = new CardReplyStateView("uncertain", PendingReplyId: "req_1", Reason: "A message may not have arrived. Check the agent's terminal, then release it."),
        };

        return OnPanel(live ? Live : Quiet, reply, frame, (window, panel, _) =>
        {
            Assert.Equal((live, !live, !live), (Named<Grid>(panel, "DetailReleaseRow").IsEffectivelyVisible,
                Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible, Named<TextBox>(panel, "DetailReplyBox").IsEffectivelyVisible));

            _server.CardReplies = live ? Reply("terminal") : reply;   // what the server answers after a release
            Named<Button>(panel, live ? "DetailReleaseOnly" : "DetailReplyRelease").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.Equal(["req_1"], _server.ReleasedReplies, StringComparer.Ordinal);
            Assert.Empty(_server.SentReplies);   // a release frees the send and sends nothing
            if (live)
            {
                // the box is closed here, so the row says that it was done and offers no second press
                Assert.Contains(RowTexts(panel), static t => t.StartsWith("Released.", StringComparison.Ordinal));
                Assert.False(Named<Button>(panel, "DetailReleaseOnly").IsEffectivelyVisible);
            }

            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData("Waiting, no agent runs. You can take the message back.", "card-reply-folder-before")]
    [InlineData("The folder /src/trips is missing, so put it back and the agent comes back by itself. Your message waits.", "card-reply-folder")]
    public Task A_message_that_waits_with_no_agent_shows_its_whole_reason(string note, string frame)
    {
        var reply = Reply("terminal") with
        {
            Reply = new CardReplyStateView("unavailable", Target: "tok-w", Reason: "No agent of this card is running.", CanWait: true, Waiting: [new CardReplyWaitingView("id-1", note, "carry on with the fix", "owner")]),
        };

        return OnPanel(Quiet, reply, frame, (_, panel, _) =>
        {
            Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, note, StringComparison.Ordinal) && t.TextWrapping == Avalonia.Media.TextWrapping.Wrap);
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_refused_release_says_why_under_a_live_terminal(bool gone)
    {
        const string why = "Sindri did not answer";
        var reply = Reply("terminal") with
        {
            Reply = new CardReplyStateView("uncertain", PendingReplyId: "req_1", Reason: "A message may not have arrived."),
        };
        _server.ReleaseError = new Error("SND-UI-002", ErrorKind.Unavailable, why);

        return OnPanel(Live, reply, "card-reply-release-refused", (window, panel, _) =>
        {
            // Sindri gone: the read after the release fails too
            _server.CardRepliesError = gone ? _server.ReleaseError : null;
            Named<Button>(panel, "DetailReleaseOnly").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.Contains(RowTexts(panel), t => t.Contains(why, StringComparison.Ordinal));
            Assert.False(Named<TextBox>(panel, "DetailReplyBox").IsEffectivelyVisible);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task A_send_that_gets_stuck_while_the_card_is_open_shows_the_row_with_the_next_board_read() =>
        OnPanel(Live, Reply("terminal"), "card-reply-stuck-while-open", async (window, panel, _) =>
        {
            var hub = Assert.IsType<BoardHubViewModel>(panel.DataContext);
            _server.CardReplies = Reply("terminal") with
            {
                Reply = new CardReplyStateView("uncertain", PendingReplyId: "req_1", Reason: "A message may not have arrived."),
            };

            await hub.Refresh(_url, Token);   // the board itself is as it was
            Settle(window);

            Assert.True(Named<Grid>(panel, "DetailReleaseRow").IsEffectivelyVisible);
        });

    [Theory]
    [InlineData(true, "DetailReleaseOnly")]
    [InlineData(false, "DetailReplyRelease")]
    public Task Until_the_server_answers_the_release_button_stays_and_is_off(bool live, string name)
    {
        const string why = "Sindri did not answer";
        var reply = Reply("terminal") with
        {
            Reply = new CardReplyStateView("uncertain", PendingReplyId: "req_1", Reason: "A message may not have arrived."),
        };
        _server.ReleaseError = new Error("SND-UI-002", ErrorKind.Unavailable, why);

        return OnPanel(live ? Live : Quiet, reply, frame: null, (window, panel, _) =>
        {
            Named<Button>(panel, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // refused at once
            Settle(window);
            _server.ReleaseGate = new TaskCompletionSource();

            Named<Button>(panel, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            var button = Named<Button>(panel, name);
            Assert.Equal((true, false), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled));
            if (live)
            {
                Assert.DoesNotContain(RowTexts(panel), static t => t.Contains(why, StringComparison.Ordinal));   // the last try's refusal is gone
            }

            _server.ReleaseGate.SetResult();
            Settle(window);
            return Task.CompletedTask;
        });
    }

    private static IEnumerable<string> RowTexts(Control panel) =>
        Named<Grid>(panel, "DetailReleaseRow").GetVisualDescendants().OfType<TextBlock>().Select(static t => t.Text ?? string.Empty);

    private static BoardCardView Live => BoardSamples.Card("crd_live", "In Progress", "Trip planner dates", sessions: 1);

    private static BoardCardView Quiet => BoardSamples.Card("crd_ask", "To Do", "Sign off the design");

    private static CardReplyDetailView Reply(string route, bool freeText = false, bool inTerminal = false) => new(
        new CardReplyVersionView(4),
        [new CardReplyRowView("human:owner", "go on", BoardSamples.Noon)],
        new CardReplyStateView("ready", route, "tok", Question: "Approve the design?", Choices: string.Equals(route, "question", StringComparison.Ordinal) ? ["approve", "hold"] : null,
            LastMessage: "Which one?", FreeText: freeText, InTerminal: inTerminal));

    private async Task OnPanel(BoardCardView card, CardReplyDetailView reply, string? frame, Func<Window, BoardCardDetailPanel, FakeTerminalConnector, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardTerminalOnlyTests).Assembly).Dispatch(async () =>
        {
            const string ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
            const string screen = """{"t":"frame","seq":1,"rows":["$ claude","Which one should I use?","> "],"cursor":{"x":2,"y":2},"w":60,"h":3,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";
            var connector = new FakeTerminalConnector { Script = [ready, screen], StaysOpen = true };
            _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
            _server.CardReplies = reply;
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 520, Height = 720 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                await hub.LoadReplies(Token);
                await Task.Delay(50, Token);
                Settle(window);
                if (frame is not null)
                {
                    FrameFile.Save(window, frame);
                }

                await body(window, panel, connector);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static T Named<T>(Control root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
