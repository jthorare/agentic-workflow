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
/// The tmux server stalls (SIGSTOP) while somebody types. What was typed arrives whole and in order, or not at all: no text without its Enter,
/// and nothing on another server. Only servers these tests start are signalled.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed partial class TmuxStalledServerTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private readonly PrivateTmux _tmux = new();
    private readonly FakeTimeProvider _time = new();
    private int _server;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Got => Path.Combine(_tmux.Scratch, "got");

    public void Dispose()
    {
        Signal("-CONT");   // a stopped server would hang 'kill-server'
        var first = _server;
        _tmux.Dispose();
        if (first != 0)
        {
            Signal(first, "-KILL");   // the one whose socket file a test deleted is out of 'kill-server' reach
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Text_and_Enter_typed_during_a_stall_arrive_once_and_in_order(bool closeTheView)
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        var pane = await Ready(source);

        Signal("-STOP");
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, Code(await RunOut(pane.SendText("during-stop", Token))));
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, Code(await Soon(pane.SendKey("Enter", Token))));
        if (closeTheView)
        {
            await pane.DisposeAsync();
        }

        Signal("-CONT");
        await Arrives("during-stop\n");

        if (!closeTheView)
        {
            _ = await Soon(pane.SendText("after-cont", Token));
            _ = await Soon(pane.SendKey("Enter", Token));
            await Arrives("during-stop\nafter-cont\n");
            await pane.DisposeAsync();
        }
    }

    [Fact]
    public async Task An_Enter_during_a_stall_follows_the_paste_before_it()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        await using var pane = await Ready(source);
        Assert.Equal(string.Empty, Code(await Soon(pane.Paste("pasted-before", Token))));

        Signal("-STOP");
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, Code(await RunOut(pane.SendKey("Enter", Token))));
        Signal("-CONT");

        await Arrives("pasted-before\n");
    }

    [Fact]
    public async Task After_a_paste_refused_in_a_stall_no_Enter_follows_and_the_view_ends()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        await using var pane = await Ready(source);

        Signal("-STOP");
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, Code(await Soon(pane.Paste("pasted-during", Token))));
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, Code(await RunOut(pane.SendKey("Enter", Token))));
        Signal("-CONT");
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, Code(await Soon(pane.SendKey("Enter", Token))));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var frame in pane.Frames(limit.Token))
            {
                Assert.NotNull(frame);
            }
        });
        Assert.False(limit.IsCancellationRequested, "the view did not end");

        await Task.Delay(TimeSpan.FromMilliseconds(500), TimeProvider.System, Token);   // nothing to wait for: an Enter that did get through has had its time
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(Got, Token));
    }

    [Fact]
    public async Task A_server_that_never_comes_back_keeps_no_client()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        await using var pane = await Ready(source);
        var client = int.Parse(_tmux.Run("list-clients", "-F", "#{client_pid}")!.Trim(), CultureInfo.InvariantCulture);

        Signal("-STOP");
        _ = await RunOut(pane.SendText("never", Token));
        _ = await Soon(pane.SendKey("Enter", Token));
        Assert.True(Runs(client), "the client was ended before the bound, with keys still waiting");

        _time.Advance(TimeSpan.FromSeconds(31));

        for (var i = 0; i < 200 && Runs(client); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Token);
        }

        Assert.False(Runs(client), "the client is still running");
    }

    [Fact]
    public async Task A_server_that_takes_the_path_during_a_stall_gets_nothing()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        await using var pane = await Ready(source);
        var path = _tmux.Run("display-message", "-p", "#{socket_path}")!.Trim();

        Signal("-STOP");
        File.Delete(path);
        _ = StartServer("cat");
        _ = await RunOut(pane.SendText("meant-for-the-first", Token));
        _ = await Soon(pane.SendKey("Enter", Token));
        _ = await Soon(pane.Paste("pasted-for-the-first", Token));
        Signal("-CONT");

        await Arrives("meant-for-the-first\n");
        Assert.DoesNotContain("for-the-first", _tmux.Run("capture-pane", "-p", "-t", Session), StringComparison.Ordinal);
        Assert.Equal("0", _tmux.Run("display-message", "-p", "-t", Session, "#{cursor_y}")!.Trim());
    }

    private async Task<T> RunOut<T>(ValueTask<T> call)
    {
        var running = call.AsTask();
        _time.Advance(TimeSpan.FromSeconds(6));   // past the client's budget
        return await running.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
    }

    private static Task<T> Soon<T>(ValueTask<T> call) => call.AsTask().WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

    private async Task Arrives(string expected)
    {
        var got = string.Empty;
        for (var i = 0; i < 200; i++)
        {
            got = await File.ReadAllTextAsync(Got, Token);
            if (string.Equals(got, expected, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Token);
        }

        Assert.Equal(expected, got);
    }

    private static string Code(Result<Unit> result) => result.Match(static _ => string.Empty, static error => error.Code);

    private int StartServer(string command)
    {
        Assert.NotNull(_tmux.Run("new-session", "-d", "-s", Session, "-x", "120", "-y", "36", command));
        return int.Parse(_tmux.Run("display-message", "-p", "#{pid}")!.Trim(), CultureInfo.InvariantCulture);
    }

    private TmuxTerminalPaneSource Source() =>
        new(_tmux.Options, new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, "%0", Foreign: false) { ServerPid = _server }), warn: null, _time, clients: 32);

    private static async Task<IOpenTerminalPane> Ready(TmuxTerminalPaneSource source)
    {
        var pane = (await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), size: null, Token)).Value;
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane).WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token));
        return pane;
    }

    private void Signal(string signal)
    {
        if (_server != 0)
        {
            Signal(_server, signal);
        }
    }

    private static void Signal(int pid, string signal)
    {
        using var kill = Process.Start(new ProcessStartInfo("kill", [signal, pid.ToString(CultureInfo.InvariantCulture)]) { UseShellExecute = false, RedirectStandardError = true })!;
        _ = kill.WaitForExit(10_000);
    }

    private static bool Runs(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private sealed class OneTarget(TerminalTarget target) : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult<Result<TerminalTarget>>(target);
    }
}
