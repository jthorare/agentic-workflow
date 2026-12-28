using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using static Aw.Sindri.Ui.Phone.Tests.SessionPage.FakeSession;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <content>What is kept of a message, and what of it comes back after the app ended.</content>
public sealed partial class SessionTabTests
{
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

    // why: a match with the earlier one would take the second away, and its "Try again" with it
    [Fact]
    public Task The_same_words_from_a_minute_before_do_not_settle_a_kept_one() => OnUi(async () =>
    {
        _computer.Now = View("idle", Said(1, "you", "go on") with { At = _clock.GetUtcNow().AddMinutes(-1) });
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        await Say(Page(), "go on");

        var bubble = Page().Chat.Lines.OfType<ChatBubble>().Last();

        Assert.True(bubble.CanRetry);
        Assert.Equal("go on", Assert.Single(_computer.Kept!.Messages).Text);
    });

    [Fact]
    public Task A_lost_retry_of_an_uncertain_one_can_still_be_taken_away_also_after_a_restart() => OnUi(async () =>
    {
        _computer.Answer = static b => new MateMessageResult(b.Id, "uncertain");
        var first = Page();
        await Say(first, "go on");
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        var bubble = first.Chat.Lines.OfType<ChatBubble>().Last();

        await bubble.Retry.Run();

        Assert.True(bubble is { CanDismiss: true, CanRetry: true });
        first.Dispose();
        Assert.True(Page().Chat.Lines.OfType<ChatBubble>().Last() is { CanDismiss: true, CanRetry: true });
    });

    [Fact]
    public Task One_that_an_older_page_holds_leaves_the_kept_file() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView("a", "idle", [Said(10, "mate", "Later.")], Earlier: true));
        var page = Page();
        _computer.Now = View("idle", Said(10, "mate", "Later."));
        _computer.Answer = static _ => SindriUiErrors.Unreachable.With("the link dropped");
        await Say(page, "go on");
        _ = Assert.Single(_computer.Kept!.Messages);
        _computer.Older = new MateMessagesView("a", "idle", [Said(12, "you", "go on") with { At = _clock.GetUtcNow() }]);
        page.Dispose();
        _computer.Now = new SessionRead(new MateMessagesView("a", "idle", [Said(20, "mate", "Much later.")], Earlier: true));

        await Page().Chat.LoadOlder();

        Assert.Empty(_computer.Kept!.Messages);
    });
}
