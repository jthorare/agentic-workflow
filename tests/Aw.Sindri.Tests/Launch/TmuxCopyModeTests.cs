using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// Typing into a pane somebody scrolled up in tmux (copy mode) jumps back to the live end, so no key reaches copy mode's bindings; looking never does.
/// Heavy: it starts tmux.
/// </summary>
[Lane(TestLane.Heavy)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxCopyModeTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private readonly PrivateTmux _tmux = new();
    private TmuxTerminalPaneSource? _source;
    private Process? _person;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Got => Path.Combine(_tmux.Scratch, "got");

    public void Dispose()
    {
        _source?.Dispose();
        // first the person, and their open prompt with them: a server killed around it stayed behind, with the client
        _person?.Kill();
        _person?.WaitForExit();
        _person?.Dispose();
        _tmux.Dispose();
    }

    // With no control client (a cap of 0 attaches none) the keys are spawned: the same must hold there.
    [Theory]
    [InlineData(32, true)]
    [InlineData(32, false)]
    [InlineData(0, true)]
    public async Task Keys_and_a_paste_arrive_whole_and_in_order(int clients, bool scrolledUp)
    {
        await using var pane = await Open(clients);
        if (scrolledUp)
        {
            CopyMode();
        }

        Assert.True((await pane.SendText("g", Token)).IsSuccess);
        Assert.True((await pane.Paste("/1 q", Token)).IsSuccess);
        Assert.True((await pane.SendText("x", Token)).IsSuccess);
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        await Arrives("g/1 qx\n");
        Assert.Equal("0", InMode());
    }

    [Theory]
    [InlineData("emacs")]
    [InlineData("vi")]
    public async Task Typing_arrives_while_a_person_has_a_search_prompt_open_in_copy_mode(string keys)
    {
        await using var pane = await Open(32);
        Assert.NotNull(_tmux.Run("set-option", "-g", "mode-keys", keys));
        _person = _tmux.Client(Session);
        var name = await Person(_person.Id);
        CopyMode();
        Assert.NotNull(_tmux.Run("command-prompt", "-b", "-t", name, "-p", "(search up)", "send-keys -X search-backward '%%'"));

        Assert.True((await pane.SendText("/5g", Token)).IsSuccess);
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        await Arrives("/5g\n");
    }

    [Fact]
    public async Task Looking_resizing_scrolling_and_the_wheel_leave_copy_mode_alone()
    {
        await using var pane = await Open(32, "printf '\\033[?1049h\\033[?1000h\\033[?1006h'; ", "1 1");
        CopyMode();

        pane.Attend(PaneAttention.Visible);
        pane.Attend(PaneAttention.Focused);
        Assert.True((await pane.Resize(new HostSize(60, 20), Token)).IsSuccess);
        Assert.True((await pane.Scroll(3, Token)).IsSuccess);
        Assert.True((await pane.Wheel(3, 1, 1, Token)).IsSuccess);
        await foreach (var frame in pane.Frames(Token))
        {
            Assert.True(frame.InMode);
            break;
        }

        Assert.Equal("1", InMode());
        Assert.NotNull(_tmux.Run("send-keys", "-t", Session, "-X", "cancel"));
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await Arrives("\n");   // nothing of the wheel got through while scrolled up

        Assert.True((await pane.Wheel(3, 1, 1, Token)).IsSuccess);
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await Arrives("\n\u001b[<64;1;1M\n");
    }

    private void CopyMode()
    {
        Assert.NotNull(_tmux.Run("copy-mode", "-t", Session));
        Assert.Equal("1", InMode());
    }

    private string InMode() => (_tmux.Run("display-message", "-p", "-t", Session, "#{pane_in_mode}") ?? string.Empty).Trim();

    private async Task<IOpenTerminalPane> Open(int clients, string before = "", string modes = "0 0")
    {
        var session = new HostSession(Session, _tmux.Scratch, ["sh", "-c", before + "exec cat > '" + Got + "'"], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Size = new HostSize(80, 24),
        };
        Assert.True((await new TmuxSessionHost(_tmux.Options).Start(session, TimeSpan.FromSeconds(10), Token)).IsSuccess);
        await Until(() => (_tmux.Run("display-message", "-p", "-t", Session, "#{alternate_on} #{mouse_any_flag}") ?? string.Empty).Trim() == modes && File.Exists(Got));
        _source = new TmuxTerminalPaneSource(_tmux.Options, new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, Session, Foreign: false)), clients: clients);
        var pane = (await _source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), size: null, Token)).Value;
        Assert.Equal(clients > 0, await TmuxTerminalPaneSource.ControlReady(pane).WaitAsync(TimeSpan.FromSeconds(20), TimeProvider.System, Token));
        return pane;
    }

    // The control client the test attached: the one whose process it started.
    private async Task<string> Person(int pid)
    {
        var line = string.Empty;
        await Until(() => (line = (_tmux.Run("list-clients", "-F", "#{client_pid} #{client_name}") ?? string.Empty).Split('\n')
            .FirstOrDefault(l => l.StartsWith(string.Create(CultureInfo.InvariantCulture, $"{pid} "), StringComparison.Ordinal)) ?? string.Empty).Length > 0);
        return line.Split(' ', 2)[1];
    }

    private async Task Arrives(string expected)
    {
        for (var i = 0; i < 200 && !string.Equals(await File.ReadAllTextAsync(Got, Token), expected, StringComparison.Ordinal); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Token);
        }

        Assert.Equal(expected, await File.ReadAllTextAsync(Got, Token));
    }

    private static async Task Until(Func<bool> met)
    {
        for (var i = 0; i < 400 && !met(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Token);
        }

        Assert.True(met());
    }

    private sealed class OneTarget(Kernel.Result<TerminalTarget> answer) : ITerminalPaneLocator
    {
        public ValueTask<Kernel.Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }
}
