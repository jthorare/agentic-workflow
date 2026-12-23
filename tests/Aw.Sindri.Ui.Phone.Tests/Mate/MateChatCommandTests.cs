using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The agent's own commands stay out of the chat (issue 5668): "/clear" would end the conversation, and "!" runs a shell command.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatCommandTests
{
    private readonly List<MateMessageBody> _sent = [];
    private readonly MateChat _chat;

    public MateChatCommandTests()
    {
        _chat = new MateChat(
            static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [])),
            (body, _) =>
            {
                _sent.Add(body);
                return Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered"));
            },
            new FakeTimeProvider(KnownInstants.Epoch));
    }

    [Theory]
    [InlineData("/clear")]
    [InlineData("  /clear")]
    [InlineData("\n/clear")]
    [InlineData("\r\n !ls")]
    [InlineData("\ufeff/clear")]
    [InlineData("\u200b/clear")]
    [InlineData("\u2060!ls")]
    public void A_command_stays_in_the_box_and_points_to_the_terminal(string text) => UiPump.Run(async () =>
    {
        await Say(text);

        Assert.Empty(_sent);
        Assert.Empty(_chat.Lines);
        Assert.Equal((text, "Commands that start with / or ! only work in the terminal.", true), (_chat.Draft, _chat.Note, _chat.NeedsTerminal));
        _chat.Shown(on: false);
    });

    [Theory]
    [InlineData("what does /clear do?")]
    [InlineData("stop!")]
    public void A_slash_further_on_is_only_text(string text) => UiPump.Run(async () =>
    {
        await Say(text);

        Assert.Equal((text, null, false), (Assert.Single(_sent).Text, _chat.Note, _chat.NeedsTerminal));
        _chat.Shown(on: false);
    });

    [Fact]
    public void The_next_text_takes_the_note_away() => UiPump.Run(async () =>
    {
        await Say("/clear");
        await Say("push it");

        Assert.Equal("push it", Assert.Single(_sent).Text);
        Assert.Equal((null, false), (_chat.Note, _chat.NeedsTerminal));
        _chat.Shown(on: false);
    });

    private async Task Say(string text)
    {
        _chat.Shown(on: true);
        await Task.Yield();
        _chat.Draft = text;
        await _chat.Send.Run();
    }
}
