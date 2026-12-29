using System.Globalization;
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
    private TmuxTerminalPaneSource? _source;
    private OneTarget? _locator;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _source?.Dispose();
        _tmux.Dispose();
    }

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

    [Theory]
    [InlineData(45, 30)]
    [InlineData(70, 28)]
    public async Task A_view_that_died_silently_does_not_make_its_size_the_original_one(int cols, int rows)
    {
        var dead = await Open();
        Assert.True((await dead.Resize(new HostSize(45, 30), Token)).IsSuccess);
        var back = await View();   // the phone is back before the dead view is noticed
        Assert.True((await back.Resize(new HostSize(cols, rows), Token)).IsSuccess);

        await dead.DisposeAsync();
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"{cols} {rows}"), Size());   // the view on screen keeps its size
        Assert.True((await back.Resize(new HostSize(60, 20), Token)).IsSuccess);
        await back.DisposeAsync();

        Assert.Equal("120 36", Size());
    }

    [Fact]
    public async Task A_view_that_leaves_gives_the_window_back_to_the_view_that_is_still_open()
    {
        var computer = await Open();
        Assert.True((await computer.Resize(new HostSize(100, 40), Token)).IsSuccess);
        var phone = await View();
        Assert.True((await phone.Resize(new HostSize(45, 30), Token)).IsSuccess);

        await phone.DisposeAsync();
        Assert.Equal("100 40", Size());
        await computer.DisposeAsync();

        Assert.Equal("120 36", Size());
    }

    [Fact]
    public async Task A_computer_that_leaves_before_the_phone_changes_nothing_until_the_phone_leaves()
    {
        var computer = await Open();
        Assert.True((await computer.Resize(new HostSize(100, 40), Token)).IsSuccess);
        var phone = await View();
        Assert.True((await phone.Resize(new HostSize(45, 30), Token)).IsSuccess);

        await computer.DisposeAsync();
        Assert.Equal("45 30", Size());
        await phone.DisposeAsync();

        Assert.Equal("120 36", Size());
    }

    [Fact]
    public async Task A_size_someone_else_gave_over_two_views_stays_after_both()
    {
        var computer = await Open();
        Assert.True((await computer.Resize(new HostSize(100, 40), Token)).IsSuccess);
        var phone = await View();
        Assert.True((await phone.Resize(new HostSize(45, 30), Token)).IsSuccess);
        Assert.NotNull(_tmux.Run("resize-window", "-t", Session, "-x", "100", "-y", "40"));   // the computer's own size, by chance

        await phone.DisposeAsync();
        await computer.DisposeAsync();

        Assert.Equal("100 40", Size());
    }

    [Fact]
    public async Task A_size_someone_else_gave_between_two_views_is_the_one_that_comes_back()
    {
        var first = await Open();
        Assert.True((await first.Resize(new HostSize(45, 30), Token)).IsSuccess);
        Assert.NotNull(_tmux.Run("resize-window", "-t", Session, "-x", "90", "-y", "25"));
        var second = await View();
        Assert.True((await second.Resize(new HostSize(50, 20), Token)).IsSuccess);

        await first.DisposeAsync();
        Assert.Equal("50 20", Size());
        await second.DisposeAsync();

        Assert.Equal("90 25", Size());
    }

    [Fact]
    public async Task A_view_that_names_the_socket_by_its_path_shares_the_window_with_one_that_names_it()
    {
        var card = await Open();
        var path = _tmux.Run("display-message", "-p", "-t", Session, "#{socket_path}")!.Trim();
        var server = int.Parse(_tmux.Run("display-message", "-p", "-t", Session, "#{pid}")!.Trim(), CultureInfo.InvariantCulture);
        _locator!.Answer = new TerminalTarget(path, SocketIsPath: true, Session, Session, Foreign: false) { ServerPid = server };
        var wall = await View();
        Assert.True((await card.Resize(new HostSize(60, 30), Token)).IsSuccess);
        Assert.True((await wall.Resize(new HostSize(100, 30), Token)).IsSuccess);

        await wall.DisposeAsync();

        Assert.Equal("60 30", Size());
        Assert.Equal("manual", _tmux.Run("show-options", "-w", "-v", "-t", Session, "window-size")?.Trim());
        await card.DisposeAsync();
        Assert.Equal("120 36", Size());
    }

    [Fact]
    public async Task A_foreign_window_is_never_resized()
    {
        await (await Open()).DisposeAsync();
        using var source = Source(foreign: true);
        var one = await View(source);
        var two = await View(source);

        Assert.True((await one.Resize(new HostSize(45, 30), Token)).IsSuccess);
        Assert.True((await two.Resize(new HostSize(60, 20), Token)).IsSuccess);
        await one.DisposeAsync();
        await two.DisposeAsync();

        Assert.Equal("120 36", Size());
        Assert.Equal(string.Empty, _tmux.Run("show-options", "-w", "-v", "-t", Session, "window-size")?.Trim());
    }

    [Theory]
    [InlineData(false, true, "45 30")]
    [InlineData(true, false, "120 36")]
    public async Task What_the_pane_says_about_resizing_is_what_a_size_does(bool foreign, bool resizable, string after)
    {
        await (await Open()).DisposeAsync();
        using var source = Source(foreign);
        await using var pane = await View(source);

        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);

        Assert.Equal((resizable, after), (pane.Resizable, Size()));
    }

    [Fact]
    public async Task Closing_gives_the_size_back_while_the_control_client_stays_attached()
    {
        var pane = await Open();
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane).WaitAsync(TimeSpan.FromSeconds(10), Token));

        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);
        Assert.Equal("45 30", Size());
        await pane.DisposeAsync();

        Assert.Equal("1", _tmux.Run("display-message", "-p", "-t", Session, "#{session_attached}")?.Trim());   // the client outlives the stream
        Assert.Equal("120 36", Size());
    }

    private string? Size() => _tmux.Run("display-message", "-p", "-t", Session, "#{window_width} #{window_height}")?.Trim();

    private async Task<IOpenTerminalPane> Open()
    {
        var host = new TmuxSessionHost(_tmux.Options);
        var session = new HostSession(Session, _tmux.Scratch, ["sh", "-c", "cat"], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Size = new HostSize(120, 36),
        };
        Assert.True((await host.Start(session, TimeSpan.FromSeconds(15), CancellationToken.None)).IsSuccess);
        return await View();
    }

    // One source serves every view of a session, as in Sindri.
    private Task<IOpenTerminalPane> View() => View(_source ??= Source(foreign: false));

    private static async Task<IOpenTerminalPane> View(TmuxTerminalPaneSource source) =>
        (await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), size: null, Token)).Value;

    private TmuxTerminalPaneSource Source(bool foreign) =>
        new(_tmux.Options, _locator = new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, Session, foreign)));

    private sealed class OneTarget(TerminalTarget answer) : ITerminalPaneLocator
    {
        public TerminalTarget Answer { get; set; } = answer;

        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult<Result<TerminalTarget>>(Answer);
    }
}
