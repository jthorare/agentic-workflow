using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;
using Aw.Meta.Features.LaneRecycle;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.LaneRecycle;

// #4598: in a pane too narrow for Claude's input box frame, the typed /clear can't be checked and the keys land as garbage.
public sealed class RecycleNarrowPaneTests
{
    private const string Digest = "/home/x/digests/t1-api-2026-10-17.md";
    private readonly MetaWorld _world = new();

    private LaneRecycleService Service(Action? onWait = null)
    {
        var delay = onWait is null ? (IDelay)_world.Delay : new NewSessionAppears(_world.Delay, onWait);
        var runner = new RecycleRunner(new PaneSubmitter(_world.Panes, delay), _world.LaneSessions, _world.LaneFiles, _world.Log, delay, _world.Clock, new RecycleSettler(_world.Messages, _world.Sync, _world.Clock));
        return new LaneRecycleService(
            _world.Config,
            new RecycleGuard(_world.LaneFiles, _world.LaneSessions, _world.Digests, _world.Context, _world.Clock),
            runner,
            new SwitchRunner(new PaneSubmitter(_world.Panes, delay), _world.LaneSessions, _world.Runner, _world.Log, delay, _world.Clock),
            new RecycleWaiter(new InMemoryWaiterLauncher(), _world.LaneFiles, new InMemoryProcessLiveness(), new LaneBeats(_world.Values, delay), runner, _world.Log, _world.Clock));
    }

    private async Task Ready(int width)
    {
        await _world.Ready();
        _world.LaneFiles.Put(new LaneRecord("api", SessionId.From("s-old"), Agent: null, A.At(1)));
        _world.LaneSessions.Set("t1-api", "s-old");
        _world.Panes.Put("t1-api", "claude");
        _world.Panes.SetWidth("t1-api", width);
        _world.ClaudeTranscripts.PutUsage("s-old", 206_000, A.At(30));
        _world.Digests.Put(Digest, 1200, _world.Clock.GetUtcNow().AddMinutes(-5));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pane_below_the_minimum_width_gets_no_keys_and_the_error_names_the_pane_its_width_and_the_resize_fix()
    {
        await Ready(width: 5);

        var result = await Service().Handle(new LaneRecycleRequest("api", Digest, DryRun: false), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.PaneTooNarrow.Code, result.Error.Code);
        Assert.Contains("t1-api", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("5 columns", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("tmux -L t1 resize-window -t t1-api -x 160 -y 40", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Enters);
        Assert.Equal(string.Empty, _world.Panes.InputBox("t1-api"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pane_at_the_minimum_width_still_recycles()
    {
        await Ready(PaneSubmitter.MinPaneWidth);

        var result = await Service(() => _world.LaneSessions.Set("t1-api", "s-new")).Handle(new LaneRecycleRequest("api", Digest, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal("s-new", result.Value.NewSession);
    }

    private sealed class NewSessionAppears(IDelay inner, Action onWait) : IDelay
    {
        public ValueTask Wait(TimeSpan duration, CancellationToken cancellationToken)
        {
            onWait();
            return inner.Wait(duration, cancellationToken);
        }
    }
}
