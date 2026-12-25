using System.Diagnostics;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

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

    [Theory]
    [InlineData("paste")]
    [InlineData("resize")]
    public async Task A_client_still_on_the_first_server_does_not_vouch_for_a_command_that_goes_by_path(string input)
    {
        _first = StartServer();
        using var source = Source(_first, clients: 32);
        await using var pane = (await source.Open(Ref, size: null, Token)).Value!;
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        Swap();
        var sent = string.Equals(input, "paste", StringComparison.Ordinal) ? await pane.Paste("pasted-for-the-first", Token) : await pane.Resize(new HostSize(90, 20), Token);

        Assert.Equal(SindriErrors.AgentPaneGone.Code, Code(sent));
        AssertTheSecondServerIsUntouched();
    }

    [Fact]
    public async Task After_a_refused_paste_the_client_on_the_first_server_still_types()
    {
        _first = StartServer();
        using var source = Source(_first, clients: 32);
        await using var pane = (await source.Open(Ref, size: null, Token)).Value!;
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        Swap();
        Assert.Equal(SindriErrors.AgentPaneGone.Code, Code(await pane.Paste("pasted-for-the-first", Token)));

        Assert.Equal(string.Empty, Code(await pane.SendText("still-typed-for-the-first", Token)));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        var echoed = false;
        await foreach (var frame in pane.Frames(limit.Token))
        {
            if (frame.Rows.Any(static row => row.Contains("still-typed-for-the-first", StringComparison.Ordinal)))
            {
                echoed = true;
                break;
            }
        }

        Assert.True(echoed);
        AssertTheSecondServerIsUntouched();
    }

    [Fact]
    public async Task A_client_attached_again_by_path_is_not_typed_through_when_another_server_answers()
    {
        _first = StartServer();
        var time = new FakeTimeProvider();
        using var source = Source(_first, clients: 32, time);
        await using var pane = (await source.Open(Ref, size: null, Token)).Value!;
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        var client = int.Parse(_tmux.Run("list-clients", "-F", "#{client_pid}")!.Trim(), CultureInfo.InvariantCulture);

        Swap();
        Kill(client);
        for (var i = 0; i < 200 && string.IsNullOrWhiteSpace(_tmux.Run("list-clients", "-F", "#{client_pid}")); i++)
        {
            time.Advance(TimeSpan.FromSeconds(2));   // past the pause before the next attach
            _ = await TmuxTerminalPaneSource.ControlReady(pane);
            await Task.Delay(50, Token);
        }

        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        Result<Unit>[] sent = [await pane.SendText("meant-for-the-first", Token), await pane.SendKey("Enter", Token)];

        Assert.All(sent, static result => Assert.Equal(SindriErrors.AgentPaneGone.Code, Code(result)));
        AssertTheSecondServerIsUntouched();
    }

    // the socket file goes, the first server lives on, and the next tmux takes the path, with a session of the same name
    private void Swap()
    {
        File.Delete(_tmux.Run("display-message", "-p", "#{socket_path}")!.Trim());
        _ = StartServer();
    }

    private void AssertTheSecondServerIsUntouched()
    {
        Assert.DoesNotContain("for-the-first", _tmux.Run("capture-pane", "-p", "-t", Session), StringComparison.Ordinal);
        Assert.Equal("120 36", _tmux.Run("display-message", "-p", "-t", Session, "#{window_width} #{window_height}")!.Trim());
    }

    private static string Code(Result<Unit> result) => result.Match(static _ => string.Empty, static error => error.Code);

    private static SessionRef Ref => new(AgentId.From("claude-code"), SessionId.From("owners"));

    private int StartServer()
    {
        Assert.NotNull(_tmux.Run("new-session", "-d", "-s", Session, "-x", "120", "-y", "36", "cat"));
        return int.Parse(_tmux.Run("display-message", "-p", "#{pid}")!.Trim(), CultureInfo.InvariantCulture);
    }

    private TmuxTerminalPaneSource Source(int server, int clients = 0, TimeProvider? time = null) =>
        new(_tmux.Options, new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, "%0", Foreign: false) { ServerPid = server }), warn: null, time, clients);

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
