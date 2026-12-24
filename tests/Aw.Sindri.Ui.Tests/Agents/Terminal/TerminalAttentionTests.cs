using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>
/// The pane's attention goes to Serve as an `attention` message (boards spec PR 4), so a focused pane is captured 15 times a second, a visible one 5 times and a
/// hidden one not at all; a `ready` that says readOnly makes the view a read-only preview with Open in Rex.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class TerminalAttentionTests
{
    private const string ReadyJson = "{\"t\":\"ready\",\"v\":1,\"host\":{\"socket\":\"s\",\"session\":\"x\",\"pane\":\"%0\"}}";
    private const string ReadOnlyReadyJson = "{\"t\":\"ready\",\"v\":1,\"host\":{\"socket\":\"rex\",\"session\":\"sess-9\",\"pane\":\"blk_1\"},\"readOnly\":true}";
    private const string FrameJson = "{\"t\":\"frame\",\"seq\":1,\"rows\":[\"\"],\"cursor\":{\"x\":0,\"y\":0},\"w\":10,\"h\":1,\"alt\":0,\"inMode\":0,\"dead\":0}";
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Plays ready and one frame; once the frame is drawn, `step` runs on the open socket.
    private static async Task<(FakeTerminalConnector Socket, TerminalFixture F)> Play(Action<TerminalSession> step, Action<TerminalSession>? before = null, string ready = ReadyJson)
    {
        var f = new TerminalFixture();
        f.View.Open(TerminalFixture.Lane("ideas"), TerminalOpenIntent.Look);
        var socket = new FakeTerminalConnector { Script = [ready, FrameJson] };
        TerminalSession? session = null;
        session = new TerminalSession(socket, f.View, _ => step(session!));
        before?.Invoke(session);
        await session.Run(new TerminalOpen(_api, "claude-code", "ideas", 120, 36), Token);
        return (socket, f);
    }

    [Fact]
    public void The_attention_message_names_one_of_three_states()
    {
        Assert.Equal("""{"t":"attention","state":"focused"}""", TerminalSocketMessages.Attention(TerminalAttention.Focused));
        Assert.Equal("""{"t":"attention","state":"visible"}""", TerminalSocketMessages.Attention(TerminalAttention.Visible));
        Assert.Equal("""{"t":"attention","state":"hidden"}""", TerminalSocketMessages.Attention(TerminalAttention.Hidden));
    }

    [Fact]
    public async Task An_attention_set_before_the_socket_opens_goes_out_once_after_ready()
    {
        var (socket, _) = await Play(_ => { }, before: s => _ = s.Attend(TerminalAttention.Visible, Token));

        Assert.Equal([TerminalSocketMessages.Attention(TerminalAttention.Visible)], socket.Sent);
    }

    [Fact]
    public async Task The_same_attention_twice_is_sent_once_and_a_change_is_sent()
    {
        var (socket, _) = await Play(s =>
        {
            _ = s.Attend(TerminalAttention.Focused, Token);
            _ = s.Attend(TerminalAttention.Focused, Token);
            _ = s.Attend(TerminalAttention.Hidden, Token);
            _ = s.Attend(TerminalAttention.Hidden, Token);
            _ = s.Attend(TerminalAttention.Visible, Token);
        });

        Assert.Equal(
            [TerminalSocketMessages.Attention(TerminalAttention.Focused), TerminalSocketMessages.Attention(TerminalAttention.Hidden), TerminalSocketMessages.Attention(TerminalAttention.Visible)],
            socket.Sent);
    }

    [Fact]
    public async Task A_pane_that_never_reported_its_attention_sends_none()
    {
        var (socket, _) = await Play(_ => { });

        Assert.Empty(socket.Sent);
    }

    [Fact]
    public async Task A_ready_that_says_readOnly_makes_the_view_a_preview_and_a_plain_ready_does_not()
    {
        var (_, preview) = await Play(_ => { }, ready: ReadOnlyReadyJson);
        var (_, plain) = await Play(_ => { });

        Assert.True(TerminalSocketMessages.Parse(ReadOnlyReadyJson).ReadOnly);
        Assert.False(TerminalSocketMessages.Parse(ReadyJson).ReadOnly);
        Assert.False(TerminalSocketMessages.Parse(FrameJson).ReadOnly);
        Assert.Equal((true, false), (preview.View.IsReadOnly, plain.View.IsReadOnly));
    }

    // The view switched to another session while the old socket's ready was still sending a queued key: the old ready's readOnly is not the new pane's.
    [Fact]
    public async Task A_ready_of_a_socket_the_view_switched_away_from_never_makes_the_new_pane_a_preview()
    {
        var f = new TerminalFixture();
        f.View.Open(TerminalFixture.Lane("ideas"), TerminalOpenIntent.Look);
        f.View.SocketOpening();
        var socket = new FakeTerminalConnector { Script = [ReadOnlyReadyJson, FrameJson], IgnoresCancellation = true };
        var session = new TerminalSession(socket, f.View, _ => { });
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(Token);
        socket.BeforeSend = async _ =>
        {
            f.View.SwitchTo(TerminalFixture.Lane("qa"));
            await ends.CancelAsync();
        };
        var queued = await session.SendKey("A", "a", Token);

        await session.Run(new TerminalOpen(_api, "claude-code", "ideas", 120, 36), ends.Token);

        Assert.Equal(TerminalKeyFate.Queued, queued);
        Assert.True(ends.IsCancellationRequested);   // the queued key's send ran, so the switch happened inside the ready
        Assert.False(f.View.IsReadOnly);
    }

    [Fact]
    public void A_read_only_preview_never_takes_the_keys_and_says_why()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Lane(), TerminalOpenIntent.Type);
        var typing = f.View.Side;

        f.View.ReadOnlyPreview(readOnly: true);
        var dropped = f.View.Side;
        f.View.ClickPane();
        f.View.PressEnterOnShownRow();
        var chord = f.View.Route("F6");

        Assert.Equal((TerminalSide.Pane, TerminalSide.List, TerminalSide.List), (typing, dropped, f.View.Side));
        Assert.Equal(TerminalKeyRoute.Page, chord);   // nothing to move to: the shell cycles its regions
        Assert.Equal("Read-only preview. Sindri can't type into this Rex block.", f.View.ReadOnlyText);
        Assert.False(f.View.IsPaneAccented);
    }

    [Fact]
    public void Open_in_Rex_shows_only_for_a_read_only_pane_with_a_Rex_block_and_names_the_block()
    {
        var asked = new List<string>();
        var rex = new TerminalFixture().Attached(TerminalFixture.Lane() with { RexBlock = "blk_1" });
        rex.View.OpenInRexRequested += (_, e) => asked.Add(e.Block);
        var plain = new TerminalFixture().Attached(TerminalFixture.Lane());
        plain.View.OpenInRexRequested += (_, e) => asked.Add(e.Block);

        rex.View.OpenInRex();   // not read-only yet: nothing
        var before = rex.View.CanOpenInRex;
        rex.View.ReadOnlyPreview(readOnly: true);
        plain.View.ReadOnlyPreview(readOnly: true);
        rex.View.OpenInRex();
        plain.View.OpenInRex();   // read-only with no block: no button, nothing asked

        Assert.Equal((false, true, false), (before, rex.View.CanOpenInRex, plain.View.CanOpenInRex));
        Assert.Equal(["blk_1"], asked);
    }

    [Fact]
    public void Opening_another_session_ends_the_preview()
    {
        var f = new TerminalFixture().Attached(TerminalFixture.Lane("ideas") with { RexBlock = "blk_1" });
        f.View.ReadOnlyPreview(readOnly: true);

        f.View.SwitchTo(TerminalFixture.Lane("qa"));

        Assert.Equal((false, string.Empty, false), (f.View.IsReadOnly, f.View.ReadOnlyText, f.View.CanOpenInRex));
    }
}
