using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// A detached session has no client whose size tmux could go back to, so the pane source puts the old size back itself when it closes. Heavy: it starts tmux.
/// </summary>
[Lane(TestLane.Heavy)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxPaneSizeTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private readonly PrivateTmux _tmux = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _tmux.Dispose();

    [Fact]
    public async Task Closing_gives_a_detached_window_the_size_it_had()
    {
        var pane = await Open();

        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);
        Assert.Equal("45 30", Size());
        await pane.DisposeAsync();

        Assert.Equal("120 36", Size());
        Assert.Equal("latest", _tmux.Run("show-options", "-w", "-v", "-t", Session, "window-size")?.Trim());
    }

    [Fact]
    public async Task Closing_keeps_the_size_someone_else_gave_the_window()
    {
        var pane = await Open();
        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);

        Assert.NotNull(_tmux.Run("resize-window", "-t", Session, "-x", "90", "-y", "25"));
        await pane.DisposeAsync();

        Assert.Equal("90 25", Size());
    }

    private string? Size() => _tmux.Run("display-message", "-p", "-t", Session, "#{window_width} #{window_height}")?.Trim();

    private async Task<IOpenTerminalPane> Open()
    {
        var host = new TmuxSessionHost(_tmux.Options);
        var session = new HostSession(Session, _tmux.Scratch, ["sh", "-c", "cat"], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Size = new HostSize(120, 36),
        };
        Assert.True((await host.Start(session, TimeSpan.FromSeconds(4), CancellationToken.None)).IsSuccess);
        var source = new TmuxTerminalPaneSource(_tmux.Options, new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, Session, Foreign: false)));
        return (await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), size: null, Token)).Value;
    }

    private sealed class OneTarget(Result<TerminalTarget> answer) : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }
}
