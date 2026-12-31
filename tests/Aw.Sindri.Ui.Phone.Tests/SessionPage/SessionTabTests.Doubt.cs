using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using static Aw.Sindri.Ui.Phone.Tests.SessionPage.FakeSession;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <content>A text that may or may not have arrived is never offered as unsent (issue 7128).</content>
public sealed partial class SessionTabTests
{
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

        Assert.Null(page.BoxLine);
        Assert.Null(page.Chat.Note);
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
}
