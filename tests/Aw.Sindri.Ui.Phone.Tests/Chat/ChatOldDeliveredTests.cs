using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>A day-old delivered message and a lost one with the same words (issue 7040): the delivered one stays to take its own line.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatOldDeliveredTests : IChatMemory
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private MateMessagesView _view = new("a", "idle", [new(1, "mate", KnownInstants.Epoch, "Ready.")]);
    private KeptChat? _kept;
    private bool _delivers = true;

    public KeptChat? Load() => _kept;

    public void Save(KeptChat chat) => _kept = chat;

    [Fact]
    public void A_line_two_pages_back_a_day_later_leaves_the_lost_one_its_retry() => UiPump.Run(async () =>
    {
        var before = Open();
        await Say(before);
        _delivers = false;
        await Say(before);
        before.Shown(on: false);
        _clock.Advance(TimeSpan.FromHours(25));
        _view = _view with { Messages = [new(9, "mate", KnownInstants.Epoch, "Done.")], Earlier = true };

        var after = Open();
        await after.LoadOlder();
        await after.LoadOlder();

        var open = Assert.Single(_kept!.Messages);
        Assert.True(open.CanRetry);
        var mine = after.Lines.OfType<ChatBubble>().Where(static b => b.IsYours).ToList();
        Assert.Equal(2, mine.Count);
        _ = Assert.Single(mine, static b => b.IsDoubtful);
        after.Shown(on: false);
    });

    private static async Task Say(ChatTalk chat)
    {
        chat.Draft = "go on";
        await chat.Send.Run();
    }

    // the line of the first "go on" stands two pages before the newest one
    private static MateMessagesView Older(long before) => before == 9
        ? new("a", "idle", [new(5, "mate", KnownInstants.Epoch, "Working.")], Earlier: true, Before: 5)
        : new("a", "idle", [new(2, "you", KnownInstants.Epoch, "go on")]);

    private ChatTalk Open()
    {
        var chat = new ChatTalk(
            (after, _, _) => Task.FromResult<Result<MateMessagesView>>(_view with { Messages = [.. _view.Messages.Where(m => after is null || m.Seq > after)] }),
            (body, _) => Task.FromResult<Result<MateMessageResult>>(_delivers ? new MateMessageResult(body.Id, "delivered") : SindriUiErrors.Unreachable.With("the link dropped")),
            _clock,
            MateChatWords.Subject)
        {
            ReadOlder = static (before, _, _) => Task.FromResult<Result<MateMessagesView>>(Older(before)),
        };
        chat.Remember(this);
        chat.Shown(on: true);
        return chat;
    }
}
