using Avalonia.Headless;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Ui.Phone.Tests.SessionPage.FakeSession;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>The page of one agent's session (issue 7040): what shows in each state, and that text that was not sent stays and never leaves by itself.</summary>
[Lane(TestLane.Integration)]
public sealed class SessionTabTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeSession _computer = new();

    [Fact]
    public Task Closed_it_is_the_chat_and_the_terminal_is_one_tap_away() => OnUi(async () =>
    {
        var page = Page();

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false, OffersTerminal: true });
        Assert.Equal(0, _computer.Streams);
        page.OpenTerminal.Execute(parameter: null);
        Assert.True(page is { ShowsChat: false, ShowsTerminal: true, OffersChat: true });
        Assert.Equal(1, _computer.Streams);
        page.Back.Execute(parameter: null);
        Assert.True(page is { ShowsChat: true, ShowsTerminal: false });
        Assert.Equal(0, _computer.Streams);
        await Task.CompletedTask;
    });

    [Fact]
    public Task Open_both_stand_side_by_side_without_a_switch() => OnUi(async () =>
    {
        var page = Page();

        page.IsWide = true;

        Assert.True(page is { ShowsChat: true, ShowsTerminal: true, ShowsSwitch: false });
        Assert.Equal(1, _computer.Streams);
        page.Dispose();
        Assert.Equal(0, _computer.Streams);
        await Task.CompletedTask;
    });

    [Theory]
    [InlineData("antigravity")]
    [InlineData("cursor")]
    public Task An_agent_without_a_transcript_is_its_terminal_alone(string provider) => OnUi(async () =>
    {
        var page = Page(provider);

        Assert.True(page is { ShowsChat: false, ShowsTerminal: true, ShowsSwitch: false, Line: null });
        Assert.Equal(0, _computer.Reads);
        await Task.CompletedTask;
    });

    [Fact]
    public Task Before_the_agent_has_started_the_terminal_shows_and_the_chat_comes_by_itself() => OnUi(async () =>
    {
        _computer.Now = NoChat();
        var page = Page();

        Assert.True(page is { ShowsChat: false, ShowsTerminal: true });
        Assert.Equal("The chat comes when the agent has started", page.Line);

        _computer.Now = View("working", Said(1, "mate", "Started."));
        await Pass(5);

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false, Line: null });
        Assert.Equal("Working…", page.BoxLine);
    });

    [Fact]
    public Task A_question_of_the_agent_turns_send_off() => OnUi(async () =>
    {
        _computer.Now = View("asking", Said(1, "mate", "Push?"));
        var page = Page();
        page.Chat.Draft = "yes";

        Assert.False(page.Chat.CanSend);
        Assert.Equal((true, "asks"), (page.OffersTerminal, page.ChatLeads));
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_session_that_takes_no_messages_is_read_only() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView("a", "idle", [Said(1, "mate", "Ready.")]), CanSend: false);
        var page = Page();

        Assert.True(page is { ShowsChat: true, ShowsBox: false, ShowsFoot: true, OffersTerminal: true });
        Assert.False(page.Chat.IsOff);
        await Task.CompletedTask;
    });

    [Fact]
    public Task An_ended_session_keeps_its_messages_and_loses_the_box() => OnUi(async () =>
    {
        var page = Page();
        _computer.Now = View("ended");
        await Pass(5);

        Assert.True(page is { ShowsChat: true, ShowsBox: false });
        _ = Assert.Single(page.Chat.Lines);
    });

    [Fact]
    public Task Away_says_from_when_and_dims_the_messages() => OnUi(async () =>
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        var page = Page();

        page.Shown(on: false);

        Assert.True(page.Chat.IsOff);
        Assert.Equal("Away. Last read " + _clock.GetUtcNow().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), page.BoxLine);
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_message_that_waits_for_the_agent_is_counted() => OnUi(async () =>
    {
        _computer.Now = View("working", Said(1, "mate", "On it."));
        var page = Page();
        await Say(page, "then run the tests");

        Assert.Equal("Working… 1 message waits", page.BoxLine);
    });

    [Fact]
    public Task A_refused_text_goes_back_into_the_box_with_the_reason() => OnUi(async () =>
    {
        _computer.Answer = static _ => new Error("SND-MATE-013", ErrorKind.Conflict, "the box holds another text");
        var page = Page();

        await Say(page, "go on");

        Assert.Equal("go on", page.Chat.Draft);
        Assert.Contains("the box holds another text", page.Chat.Note, StringComparison.Ordinal);
        Assert.Equal("1 message wasn't sent", page.BoxLine);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task An_unclear_one_says_so_and_a_tap_sends_the_same_id(bool lost) => OnUi(async () =>
    {
        _computer.Answer = lost ? static _ => SindriUiErrors.Unreachable.With("the link dropped") : static b => new MateMessageResult(b.Id, "uncertain");
        var page = Page();
        await Say(page, "go on");
        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();

        Assert.Contains("May have arrived", bubble.Caption, StringComparison.Ordinal);
        Assert.Equal("1 message may have arrived", page.BoxLine);
        await Pass(60);
        _ = Assert.Single(_computer.Sent);

        await bubble.Retry.Run();

        Assert.Equal(2, _computer.Sent.Count);
        Assert.Equal(_computer.Sent[0].Id, _computer.Sent[1].Id);
    });

    // why: the refusal says that this try typed nothing, and nothing about the first one
    [Theory]
    [InlineData("SND-CHAT-005")]
    [InlineData("SND-REMOTE-009")]
    [InlineData("SND-REMOTE-001")]
    [InlineData("SND-AUTH-002")]
    public Task A_refused_retry_of_an_unclear_one_keeps_its_id_also_after_a_restart(string code) => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var first = Page();
        await Say(first, "go on");
        _computer.Answer = _ => new Error(code, ErrorKind.Conflict, "refused this time");

        await first.Chat.Lines.OfType<ChatBubble>().Last().Retry.Run();

        Assert.Equal(string.Empty, first.Chat.Draft);
        Assert.Contains("refused this time", first.Chat.Note, StringComparison.Ordinal);
        first.Dispose();
        var page = Page();
        await Pass(5);
        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();
        Assert.Contains("May have arrived", bubble.Caption, StringComparison.Ordinal);
        await bubble.Retry.Run();
        Assert.Equal([_computer.Sent[0].Id, _computer.Sent[0].Id, _computer.Sent[0].Id], _computer.Sent.Select(static b => b.Id), StringComparer.Ordinal);
    });

    [Theory]
    [InlineData("SND-CHAT-008", "A draft stands in the agent's input box.")]
    [InlineData("SND-CHAT-009", "The agent's prompt reads letters as commands.")]
    public Task A_prompt_that_cannot_take_the_text_gives_it_back(string code, string why) => OnUi(async () =>
    {
        _computer.Answer = _ => new Error(code, ErrorKind.Conflict, why);
        var page = Page();

        await Say(page, "go on");

        Assert.Equal("go on", page.Chat.Draft);
        Assert.Contains(why, page.Chat.Note, StringComparison.Ordinal);
    });

    [Fact]
    public Task The_line_above_the_box_never_says_not_sent_of_one_that_may_have_arrived() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var page = Page();
        await Say(page, "go on");
        _computer.Answer = static _ => new Error("SND-CHAT-005", ErrorKind.Conflict, "refused this time");

        await page.Chat.Lines.OfType<ChatBubble>().Last().Retry.Run();

        Assert.Equal("1 message may have arrived", page.BoxLine);
        Assert.DoesNotContain("Not sent", page.Chat.Note, StringComparison.Ordinal);

        _computer.Now = View("idle", Said(2, "you", "go on") with { At = _clock.GetUtcNow() });
        await Pass(5);

        Assert.Equal((null, null), (page.BoxLine, page.Chat.Note));
    });

    [Fact]
    public Task Dismissing_a_doubted_one_takes_the_reason_of_its_last_try_along() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var page = Page();
        await Say(page, "go on");
        _computer.Answer = static _ => new Error("SND-CHAT-005", ErrorKind.Conflict, "refused this time");
        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();
        await bubble.Retry.Run();
        _computer.Now = View("ended");
        await Pass(5);

        await bubble.Dismiss.Run();

        Assert.Null(page.Chat.Note);
    });

    // why: the same id only gets the same answer, so without this it would stand for good
    [Fact]
    public Task One_the_computer_cannot_tell_about_can_be_taken_away_also_after_a_restart() => OnUi(async () =>
    {
        _computer.Answer = static b => new MateMessageResult(b.Id, "uncertain");
        var first = Page();
        await Say(first, "go on");
        Assert.True(first.Chat.Lines.OfType<ChatBubble>().Last() is { CanDismiss: true, CanRetry: true });
        first.Dispose();

        Assert.True(Page().Chat.Lines.OfType<ChatBubble>().Last() is { CanDismiss: true, CanRetry: true });
    });

    [Theory]
    [InlineData("idle")]
    [InlineData("ended")]
    public Task A_refused_one_can_be_taken_away_where_nothing_can_be_sent(string state) => OnUi(async () =>
    {
        _computer.Held = new TaskCompletionSource<Result<MateMessageResult>>();
        var page = Page();
        page.Chat.Draft = "go on";
        var sending = page.Chat.Send.Run();
        // why: with another text in the box, the refused one stays among the messages
        page.Chat.Draft = "next";
        _computer.Held.SetResult(new Error("SND-CHAT-003", ErrorKind.Conflict, "asking"));
        await sending;
        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();
        Assert.False(bubble.CanDismiss);

        _computer.Now = new SessionRead(new MateMessagesView("a", state, [Said(1, "mate", "Ready.")]), CanSend: false);
        await Pass(5);

        Assert.True(bubble.CanDismiss);
    });

    // why: the app may end at any save, and then the text must be in the file, in the box or as a message
    [Fact]
    public Task No_save_on_the_way_out_loses_the_text() => OnUi(async () =>
    {
        _computer.Held = new TaskCompletionSource<Result<MateMessageResult>>();
        var page = Page();
        page.Chat.Draft = "go on";
        _computer.Saves.Clear();

        var sending = page.Chat.Send.Run();

        Assert.NotEmpty(_computer.Saves);
        Assert.All(_computer.Saves, static kept => Assert.True(kept.Draft.Length > 0 || kept.Messages.Count > 0));
        _computer.Held.SetResult(new MateMessageResult("x", "delivered"));
        await sending;
    });

    // why: a resumed agent has a new conversation name for the same transcript
    [Fact]
    public Task A_kept_message_stays_when_the_same_transcript_has_a_new_conversation_name() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var first = Page();
        await Say(first, "go on");
        first.Dispose();
        _computer.Now = new SessionRead(new MateMessagesView("b", "idle", [], Continues: true));

        var bubble = Page().Chat.Lines.OfType<ChatBubble>().Last();

        Assert.True(bubble.CanRetry);
        Assert.Equal("go on", Assert.Single(_computer.Kept!.Messages).Text);
    });

    // why: it can't be sent again from here, so without this it would stand for good
    [Theory]
    [InlineData("idle")]
    [InlineData("ended")]
    public Task One_that_may_have_arrived_can_be_taken_away_where_nothing_can_be_sent(string state) => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var page = Page();
        await Say(page, "go on");
        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();
        _computer.Now = new SessionRead(new MateMessagesView("a", state, [Said(1, "mate", "Ready.")]), CanSend: false);
        await Pass(5);

        Assert.True(bubble.CanDismiss);
        _computer.Now = View("idle", Said(1, "mate", "Ready."));
        await Pass(5);
        Assert.False(bubble.CanDismiss);
    });

    [Fact]
    public Task Typed_text_is_there_again_after_the_app_ended() => OnUi(async () =>
    {
        Page().Chat.Draft = "half a sentence";

        var again = Page();
        await Pass(60);

        Assert.Equal("half a sentence", again.Chat.Draft);
        Assert.Empty(_computer.Sent);
    });

    [Fact]
    public Task A_message_on_its_way_when_the_app_ended_waits_for_a_tap() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        // why: history holds the same words from long before, which must not count as this message
        _computer.Now = View("idle", Said(1, "you", "go on") with { At = KnownInstants.Epoch.AddHours(-1) });
        await Say(Page(), "go on");

        var again = Page();
        await Pass(60);

        var bubble = again.Chat.Lines.OfType<ChatBubble>().Last();
        Assert.Contains("May have arrived", bubble.Caption, StringComparison.Ordinal);
        _ = Assert.Single(_computer.Sent);
        await bubble.Retry.Run();
        Assert.Equal(_computer.Sent[0].Id, _computer.Sent[1].Id);
    });

    [Fact]
    public Task A_kept_message_that_the_transcript_holds_is_done() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        await Say(Page(), "go on");
        _computer.Now = View("idle", Said(2, "you", "go on") with { At = _clock.GetUtcNow() });

        var again = Page();

        _ = Assert.Single(again.Chat.Lines);
        Assert.Empty(_computer.Kept!.Messages);
    });

    // why: going back and in again leaves the old page's send open, and its answer must not write over what the new page keeps
    [Fact]
    public Task A_closed_page_never_writes_over_the_page_that_replaced_it() => OnUi(async () =>
    {
        _computer.Held = new TaskCompletionSource<Result<MateMessageResult>>();
        var page = Page();
        page.Chat.Draft = "first";
        var sending = page.Chat.Send.Run();
        page.Dispose();
        var again = Page();
        again.Chat.Draft = "second";

        _computer.Held.SetResult(SindriUiErrors.Unreachable.With("the link dropped"));
        await sending;

        Assert.Equal("second", _computer.Kept!.Draft);
        Assert.Equal("first", Assert.Single(_computer.Kept.Messages).Text);
    });

    // why: a new id would type the text a second time
    [Fact]
    public Task A_retry_with_too_old_an_id_may_have_arrived_and_is_not_offered_again() => OnUi(async () =>
    {
        _computer.Answer = static _ => new Error("SND-CHAT-004", ErrorKind.Conflict, "the id is too old");
        var page = Page();

        await Say(page, "go on");

        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();
        Assert.Contains("May have arrived", bubble.Caption, StringComparison.Ordinal);
        Assert.Equal((string.Empty, false), (page.Chat.Draft, bubble.CanRetry));
    });

    [Fact]
    public Task An_ended_session_says_why_there_is_no_box_and_offers_no_terminal() => OnUi(async () =>
    {
        _computer.Now = View("ended", Said(1, "mate", "Done."));
        var page = Page();

        Assert.Equal("This session has ended", page.BoxLine);
        Assert.Equal((false, false), (page.OffersTerminal, page.ShowsTerminal));
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_read_only_session_says_where_to_type() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView("a", "idle", [Said(1, "mate", "Ready.")]), CanSend: false);

        Assert.Equal("Read only here. Type in its terminal.", Page().BoxLine);
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_link_that_drops_before_the_first_answer_leaves_a_line() => OnUi(async () =>
    {
        _computer.Waiting = new TaskCompletionSource<Result<SessionRead>>();
        var page = Page();
        Assert.Equal("Loading the chat…", page.Line);

        page.Shown(on: false);

        Assert.Equal("Away", page.Line);
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_message_keeps_the_time_of_its_first_try() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var page = Page();
        await Say(page, "go on");
        var first = _computer.Kept!.Messages[0].Tried;
        await Pass(600);

        await page.Chat.Lines.OfType<ChatBubble>().Last().Retry.Run();

        Assert.Equal(first, _computer.Kept!.Messages[0].Tried);
    });

    [Fact]
    public Task A_read_only_session_that_works_says_both() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView("a", "working", [Said(1, "mate", "Ready.")]), CanSend: false);

        Assert.Equal("Working… · Read only here. Type in its terminal.", Page().BoxLine);
        await Task.CompletedTask;
    });

    // why: the first try's time matches the transcript, and only the last one tells whether an answer is due
    [Fact]
    public Task A_message_sent_again_much_later_is_looked_for_every_second() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var page = Page();
        await Say(page, "go on");
        await Pass(600);
        await page.Chat.Lines.OfType<ChatBubble>().Last().Retry.Run();
        var reads = _computer.Reads;

        await Pass(1);

        Assert.Equal(reads + 1, _computer.Reads);
    });

    [Fact]
    public Task A_message_with_too_old_an_id_is_taken_away_by_a_tap_also_after_a_restart() => OnUi(async () =>
    {
        _computer.Answer = static _ => new Error("SND-CHAT-004", ErrorKind.Conflict, "the id is too old");
        var first = Page();
        await Say(first, "go on");
        first.Dispose();
        var page = Page();
        var bubble = page.Chat.Lines.OfType<ChatBubble>().Last();
        Assert.True(bubble.CanDismiss);

        await bubble.Dismiss.Run();

        Assert.DoesNotContain(page.Chat.Lines.OfType<ChatBubble>(), static b => b.IsYours);
        Assert.Empty(_computer.Kept!.Messages);
        Assert.Null(page.BoxLine);
    });

    // why: a tap may send it again, so it must not vanish
    [Fact]
    public Task A_message_that_can_be_sent_again_has_nothing_to_dismiss() => OnUi(async () =>
    {
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var page = Page();

        await Say(page, "go on");

        Assert.False(page.Chat.Lines.OfType<ChatBubble>().Last().CanDismiss);
    });

    [Fact]
    public Task A_computer_that_gives_the_phone_no_chat_leaves_the_terminal_and_one_line() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView(Conversation: null, "unknown", []), CanSend: false, Closed: "Not from this phone.");

        var page = Page();

        Assert.True(page is { ShowsChat: false, ShowsTerminal: true, OffersChat: false, ShowsSwitch: false });
        Assert.Equal("Not from this phone.", page.Line);
        await Pass(60);
        Assert.Equal("Not from this phone.", page.Line);
    });

    // why: the fake terminal's screen is a control, which only the UI thread of the headless tests may make
    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SessionTabTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);

    private static async Task Say(SessionTab page, string text)
    {
        page.Chat.Draft = text;
        await page.Chat.Send.Run();
    }

    private SessionTab Page(string provider = "claude-code")
    {
        var page = new SessionTab(new WallTarget(provider, "s1"), _computer, _computer.Open, _computer, _clock);
        page.Shown(on: true);
        return page;
    }

    private async Task Pass(int seconds)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        await Task.Yield();
        await Task.Yield();
    }
}
