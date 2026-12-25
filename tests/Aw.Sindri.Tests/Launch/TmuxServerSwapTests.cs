using System.Diagnostics;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// A socket path can be taken by another tmux server (its file is deleted, the server lives on, the next tmux takes the path), and that server has its own %0
/// (#6542). A target that names its server is never opened on, typed into or resized on another one.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxServerSwapTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private readonly PrivateTmux _tmux = new();
    private int _first;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _tmux.Dispose();
        Kill(_first);   // the server whose socket file the test deleted is out of 'kill-server' reach
    }

    [Fact]
    public async Task A_target_of_another_server_is_gone()
    {
        _first = StartServer();

        var other = await Source(_first + 1).Open(Ref, size: null, Token);
        var same = await Source(_first).Open(Ref, size: null, Token);

        Assert.Equal(SindriErrors.AgentPaneGone.Code, other.Match(static _ => string.Empty, static error => error.Code));
        Assert.True(same.IsSuccess);
        await same.Value!.DisposeAsync();
    }

    [Fact]
    public async Task No_key_text_paste_or_size_reaches_a_server_that_took_the_socket()
    {
        _first = StartServer();
        var opened = await Source(_first).Open(Ref, size: null, Token);
        await using var pane = opened.Value!;

        File.Delete(_tmux.Run("display-message", "-p", "#{socket_path}")!.Trim());
        _ = StartServer();

        Result<Unit>[] sent =
        [
            await pane.SendKey("Enter", Token),
            await pane.SendText("meant-for-the-first", Token),
            await pane.Paste("pasted-for-the-first", Token),
            await pane.Resize(new HostSize(90, 20), Token),
        ];

        Assert.All(sent, static result => Assert.Equal(SindriErrors.AgentPaneGone.Code, result.Match(static _ => string.Empty, static error => error.Code)));
        Assert.DoesNotContain("for-the-first", _tmux.Run("capture-pane", "-p", "-t", Session), StringComparison.Ordinal);
        Assert.Equal("120 36", _tmux.Run("display-message", "-p", "-t", Session, "#{window_width} #{window_height}")!.Trim());
    }

    private static SessionRef Ref => new(AgentId.From("claude-code"), SessionId.From("owners"));

    private int StartServer()
    {
        Assert.NotNull(_tmux.Run("new-session", "-d", "-s", Session, "-x", "120", "-y", "36", "cat"));
        return int.Parse(_tmux.Run("display-message", "-p", "#{pid}")!.Trim(), CultureInfo.InvariantCulture);
    }

    // no control client: its own connection would stay on the first server, and the calls under test are the ones that go by the path
    private TmuxTerminalPaneSource Source(int server) =>
        new(_tmux.Options, new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, "%0", Foreign: false) { ServerPid = server }), clients: 0);

    private static void Kill(int pid)
    {
        if (pid == 0)
        {
            return;
        }

        try
        {
            using var server = Process.GetProcessById(pid);
            server.Kill();
        }
        catch (ArgumentException)
        {
            // it has already ended
        }
    }

    private sealed class OneTarget(TerminalTarget target) : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult<Result<TerminalTarget>>(target);
    }
}
