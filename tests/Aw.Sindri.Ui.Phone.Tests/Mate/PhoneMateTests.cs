using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The phone's Mate tab: the Mate's terminal while it runs, and a restart only after "are you sure".</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneMateTests
{
    private static readonly Error _lost = new("SND-CLI-001", ErrorKind.Unavailable, "not running");

    private readonly List<FakeTerminal> _opened = [];
    private Result<MateStatusView> _status = Status("running");
    private Result<MateStatusView> _restarted = Status("running");
    private int _restarts;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MateStatusView Status(string state) => new(state, "snd-mate", Provider: "claude-code");

    private PhoneMateViewModel Mate() => new(
        _ => Task.FromResult(_status),
        _ =>
        {
            _restarts++;
            return Task.FromResult(_restarted);
        },
        target =>
        {
            var terminal = new FakeTerminal(target);
            _opened.Add(terminal);
            return terminal;
        });

    private IEnumerable<WallTarget> Streaming => _opened.Where(static t => !t.Closed).Select(static t => t.Target);

    [Fact]
    public async Task A_running_mate_streams_only_while_the_tab_shows()
    {
        using var mate = Mate();

        await mate.Refresh(Cancel);
        Assert.Empty(_opened);
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        Assert.Equal([new WallTarget("claude-code", "snd-mate")], Streaming);
        mate.Shown(on: false);
        Assert.Empty(Streaming);
        mate.Shown(on: true);
        _ = Assert.Single(Streaming);
    }

    [Theory]
    [InlineData("stopped", "Start the Mate")]
    [InlineData("stale", "Restart")]
    public async Task A_mate_that_does_not_run_has_no_terminal_and_says_what_to_do(string state, string action)
    {
        _status = Status(state);
        using var mate = Mate();
        mate.Shown(on: true);

        await mate.Refresh(Cancel);

        Assert.Empty(_opened);
        Assert.Equal(action, mate.ActionLabel);
        Assert.NotEmpty(mate.Message);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("stale")]
    public async Task A_restart_waits_for_are_you_sure(string state)
    {
        _status = Status(state);
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        await mate.Act.Run();
        Assert.True(mate.IsAsking);
        Assert.Equal(0, _restarts);
        await mate.Keep.Run();
        Assert.False(mate.IsAsking);
        await mate.Act.Run();
        await mate.Confirm.Run();

        Assert.Equal(1, _restarts);
        Assert.False(mate.IsAsking);
        _ = Assert.Single(Streaming);
    }

    [Fact]
    public async Task Starting_a_stopped_mate_replaces_nothing_so_it_does_not_ask()
    {
        _status = Status("stopped");
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        await mate.Act.Run();

        Assert.Equal(1, _restarts);
        _ = Assert.Single(Streaming);
    }

    // why: a yes from before the link dropped must not restart anything later
    [Fact]
    public async Task Leaving_the_tab_withdraws_the_question()
    {
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();

        mate.Shown(on: false);
        await mate.Confirm.Run();

        Assert.False(mate.IsAsking);
        Assert.Equal(0, _restarts);
    }

    [Fact]
    public async Task A_failed_restart_is_said_and_not_sent_again()
    {
        _restarted = _lost;
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();
        await mate.Confirm.Run();

        await mate.Refresh(Cancel);

        Assert.Equal(1, _restarts);
        Assert.Contains("not running", mate.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_read_says_why_and_keeps_the_terminal()
    {
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        _status = _lost;
        await mate.Refresh(Cancel);

        _ = Assert.Single(Streaming);
        Assert.Contains("not running", mate.Message, StringComparison.Ordinal);
    }

    private sealed class FakeTerminal(WallTarget target) : IWallTerminal
    {
        public WallTarget Target { get; } = target;

        public bool Closed { get; private set; }

        public Control View => null!;

        public void Dispose() => Closed = true;
    }
}
