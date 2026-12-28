using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Mate;

/// <summary>What the chat with any other session types on which screen (issue 7040), against a made-up `tmux` that draws the screens it is given.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed partial class SessionTypingScreenTests : IDisposable
{
    private const string Holding = "───\n› hello\n───\n";
    private const string Question = "  Do you want to proceed?\n❯ 1. Yes\n  2. No\n";

    private readonly PrivateTmux _tmux = new();
    private readonly FakeProcessTable _processes = new FakeProcessTable().With(new ProcessEntry(7, 1, "claude", 0, 100));

    private string Log => Path.Combine(_tmux.Scratch, "calls");

    public void Dispose() => _tmux.Dispose();

    // why: every other chat types through the same code, into the session it was asked for
    [Fact]
    public async Task Another_session_in_the_pane_gets_the_text_and_enter_in_its_own_terminal()
    {
        var typing = new SessionTyping(Host(shownAfterText: Holding), _processes);

        Assert.Equal(MateSend.Delivered, await Send(typing, "hello"));
        Assert.Equal(2, Keys().Count(static k => k.Contains("sindri-acme", StringComparison.Ordinal)));
        Assert.False(await typing.IsThere("sindri-acme", 7, 101, TestContext.Current.CancellationToken));
    }

    // why: the agent can ask for a permission while the text waits for its Enter, and the Enter would answer it
    [Fact]
    public async Task A_question_that_appears_in_the_pause_gets_no_enter()
    {
        Assert.Equal(MateSend.Uncertain, await Send(new SessionTyping(Host(shownAfterText: Holding + Question), _processes), "hello"));
        _ = Assert.Single(Keys());
    }

    [Fact]
    public async Task A_screen_that_cant_be_read_gets_no_text()
    {
        Assert.Equal(MateSend.Unreadable, await Send(new SessionTyping(Host(unreadable: true), _processes), "hello"));
        Assert.Empty(Keys());
    }

    // why: card replies, the Mate and nudges keep typing into a screen nobody can read
    [Fact]
    public async Task A_card_reply_types_into_a_screen_that_cant_be_read()
    {
        await TypeInto(Host(unreadable: true), chat: false, "hello");

        Assert.Equal(2, Keys().Length);
    }

    // why: an Enter goes only into a screen that could be read right before it
    [Fact]
    public async Task A_screen_that_goes_dark_after_the_text_gets_no_enter()
    {
        Assert.Equal(MateSend.Uncertain, await Send(new SessionTyping(Host(shownAfterText: string.Empty), _processes), "hello"));
        _ = Assert.Single(Keys());
    }

    // why: with no input box, the text would stay wherever it lands and never be sent
    [Fact]
    public async Task A_screen_without_an_input_box_gets_no_text()
    {
        Assert.Equal(MateSend.Unreadable, await Send(new SessionTyping(Host(shownBefore: "some other screen\n"), _processes), "hello"));
        Assert.Empty(Keys());
    }

    private static ValueTask<MateSend> Send(SessionTyping typing, string line) => typing.Send("sindri-acme", 7, 100, line, TestContext.Current.CancellationToken);

    private string[] Keys() => File.Exists(Log) ? [.. File.ReadAllLines(Log).Where(static l => l.Contains("send-keys", StringComparison.Ordinal))] : [];

    // an empty shownAfterText makes the screen unreadable once the text is typed
    private TmuxSessionHost Host(string? shownAfterText = null, bool unreadable = false, string? shownBefore = null)
    {
        const string empty = "───\n› \n───\n";
        var shown = Path.Combine(_tmux.Scratch, "screen");
        var next = Path.Combine(_tmux.Scratch, "next");
        var cleared = Path.Combine(_tmux.Scratch, "cleared");
        File.WriteAllText(shown, shownBefore ?? empty);
        File.WriteAllText(next, shownAfterText ?? empty);
        File.WriteAllText(cleared, empty);
        var script = Path.Combine(_tmux.Scratch, "fake-tmux");
        string[] lines =
        [
            $"""printf '%s\n' "$*" >> '{Log}'""",
            """case " $* " in""",
            """  *pane_pid*) echo "0 7";;""",
            """  *" display-message "*) echo '0 0';;""",
            unreadable ? """  *" capture-pane "*) exit 1;;""" : $"""  *" capture-pane "*) cat '{shown}';;""",
            shownAfterText is { Length: 0 } ? $"""  *" -l "*) rm '{shown}';;""" : $"""  *" -l "*) cp '{next}' '{shown}';;""",
            $"""  *" Enter "*) cp '{cleared}' '{shown}';;""",
            "esac",
            "",
        ];
        _ = ExecutableScript.Write(script, string.Join('\n', lines));
        return new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch"));
    }
}
