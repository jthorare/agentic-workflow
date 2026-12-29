using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// Rows that a pane prints after its history size was read and before its scrolled rows are (#7141). A wrapper around the real tmux prints them right
/// before the capture runs, so the order does not depend on how busy the computer is.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxScrollRaceTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private const int Back = 40;
    private readonly PrivateTmux _tmux = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // how many more scrolled captures find new rows
    private string Races => Path.Combine(_tmux.Scratch, "races");

    public void Dispose() => _tmux.Dispose();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Output_between_the_history_size_and_the_rows_does_not_move_a_scrolled_view(int races)
    {
        using var source = await Start();
        await using var pane = await Open(source);
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        var before = await Scrolled(pane, frames);

        await File.WriteAllTextAsync(Races, races.ToString(System.Globalization.CultureInfo.InvariantCulture), Token);
        var seen = new List<TerminalFrame>();
        do
        {
            Assert.True(await frames.MoveNextAsync());
            seen.Add(frames.Current);
        }
        while (seen[^1].Hist < before.Hist + (races * 20));

        Assert.All(seen, frame =>
        {
            Assert.Equal(before.Rows, frame.Rows, StringComparer.Ordinal);
            Assert.Equal(Back + (frame.Hist - before.Hist), frame.Back);
        });
    }

    [Theory]
    [InlineData(Back)]
    [InlineData(105)]   // the oldest row: no history is left above the view
    public async Task A_scrolled_pane_that_prints_before_every_capture_keeps_its_rows(int back)
    {
        using var source = await Start();
        await using var pane = await Open(source);
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        var before = await Scrolled(pane, frames, back);

        await File.WriteAllTextAsync(Races, "1000", Token);

        for (var i = 0; i < 5; i++)
        {
            Assert.True(await frames.MoveNextAsync());
            Assert.Equal(before.Rows, frames.Current.Rows, StringComparer.Ordinal);
            Assert.Equal(back + (frames.Current.Hist - before.Hist), frames.Current.Back);
        }

        Assert.True(frames.Current.Hist > before.Hist);
    }

    private static CancellationTokenSource Limit()
    {
        var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(30));
        return stop;
    }

    private static async Task<TerminalFrame> Scrolled(IOpenTerminalPane pane, IAsyncEnumerator<TerminalFrame> frames, int back = Back)
    {
        while (await frames.MoveNextAsync())
        {
            if (frames.Current.Back == back)
            {
                return frames.Current;
            }

            if (frames.Current.Hist >= 100)
            {
                Assert.True((await pane.Scroll(back, Token)).IsSuccess);
            }
        }

        throw new InvalidOperationException("the frames ended before the view was scrolled");
    }

    private static async Task<IOpenTerminalPane> Open(TmuxTerminalPaneSource source) =>
        (await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), size: null, Token)).Value;

    private async Task<TmuxTerminalPaneSource> Start()
    {
        var session = new HostSession(Session, _tmux.Scratch, ["sh", "-c", "seq 1 140; printf 'ready> '; cat"], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Size = new HostSize(120, 36),
        };
        Assert.True((await new TmuxSessionHost(_tmux.Options).Start(session, TimeSpan.FromSeconds(15), Token)).IsSuccess);

        // Only a scrolled capture has '-S'. The wrapper gets '-L <socket>' first. Ten typed Enters are twenty rows (the echo and what cat prints); it waits until tmux counts them.
        var script = Path.Combine(_tmux.Scratch, "tmux-race.sh");
        _ = ExecutableScript.Write(script, string.Join(
            "\n",
            $$"""hist() { tmux "$sockflag" "$sock" display-message -p -t {{Session}} '#{history_size}'; }""",
            "sockflag=$1; sock=$2",
            """case " $* " in""",
            """  *" capture-pane "*" -S "*)""",
            $$"""    left=$(cat '{{Races}}' 2>/dev/null || echo 0)""",
            """    if [ "$left" -gt 0 ]; then""",
            $$"""      echo $((left - 1)) > '{{Races}}'""",
            "      want=$(($(hist) + 20))",
            $$"""      tmux "$sockflag" "$sock" send-keys -t {{Session}} Enter Enter Enter Enter Enter Enter Enter Enter Enter Enter""",
            """      while [ "$(hist)" -lt "$want" ]; do sleep 0.01; done""",
            "    fi",
            "    ;;",
            "esac",
            "exec tmux \"$@\"",
            string.Empty));
        var target = new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, Session, Session, Foreign: false);
        return new TmuxTerminalPaneSource(_tmux.Options with { Executable = script }, new OneTarget(target), clients: 0);   // no control client: each call is a spawn the wrapper sees
    }

    private sealed class OneTarget(Result<TerminalTarget> answer) : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }
}
