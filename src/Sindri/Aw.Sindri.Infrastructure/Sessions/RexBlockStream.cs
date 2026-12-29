using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// One open Rex block (<see cref="RexTerminalPaneSource"/>). It reads and types over a kept connection to Rex (<see cref="RexBlockControl"/>) while there is one, and with `rex capture`,
/// `rex send` and `rex send-key` otherwise. It captures at the calm rates below, and close together after a key (<see cref="RexEchoChase"/>).
/// </summary>
/// <param name="cli">Runs `rex`.</param>
/// <param name="rex">The binary.</param>
/// <param name="block">The block id.</param>
/// <param name="facts">What Rex said about the block.</param>
/// <param name="control">The kept connection, or null; this owns it.</param>
/// <param name="size">The view's size.</param>
/// <param name="clock">The clock the waits between captures run on.</param>
internal sealed partial class RexBlockStream(RexCli cli, RexBinary rex, string block, RexBlockFacts facts, RexBlockControl? control, HostSize size, TimeProvider clock) : IOpenTerminalPane
{
    // why: a capture prints the whole history, so a wall of panes must not read as often as TerminalPoll allows
    private static readonly TimeSpan _focused = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan _visible = TimeSpan.FromMilliseconds(1500);
    private readonly RexScrollback _view = new(size.Cols, size.Rows);
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private int _attention = (int)PaneAttention.Focused;
    private int _keys;   // keys, texts, pastes and forwarded wheels: the pump chases the echo of the newest one
    private int _look;   // 1: capture now; else a wake only shows other rows of the last capture

    /// <inheritdoc/>
    public TerminalHost Host { get; } = new("rex", facts.Session, block);

    /// <inheritdoc/>
    public bool ReadOnly { get; } = !facts.CanAttach;

    /// <inheritdoc/>
    public bool StartedBySindri { get; init; }

    /// <inheritdoc/>
    public bool Resizable => false;

    /// <inheritdoc/>
    public void Attend(PaneAttention attention)
    {
        if (Interlocked.Exchange(ref _attention, (int)attention) != (int)attention)
        {
            Look();
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<TerminalFrame> Frames([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _view.StartOver();
        var chase = new RexEchoChase();
        var (ended, took, wait) = (0L, TimeSpan.Zero, (TimeSpan?)null);
        var capture = true;
        while (!cancellationToken.IsCancellationRequested)
        {
            if (capture)
            {
                await Breathe(ended, took, cancellationToken).ConfigureAwait(false);
                _ = Interlocked.Exchange(ref _look, 0);
                var keys = Volatile.Read(ref _keys);   // before the capture: only one that began after a key speaks for it
                var began = clock.GetTimestamp();
                if (await Capture(cancellationToken).ConfigureAwait(false) is not { } screen)
                {
                    yield break;   // Rex answers and no longer shows the block: the socket closes with 4016
                }

                ended = clock.GetTimestamp();
                took = clock.GetElapsedTime(began, ended);
                _view.Take(screen);
                wait = Wait(chase.After(keys, control is { Open: true }));
            }

            if (_view.Next() is { } frame)
            {
                yield return frame;
            }

            capture = await Rest(ended, wait, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => control?.DisposeAsync() ?? ValueTask.CompletedTask;   // detaching drops the connection and the polling: nothing in Rex is closed

    // The CLI also answers for a connection that broke or refused, so one place decides whether Rex or only the block is gone.
    private async Task<RexScreen?> Capture(CancellationToken cancellationToken)
    {
        if (control is { Open: true } && await control.Capture(_view.IsScrolled, cancellationToken).ConfigureAwait(false) is { } screen)
        {
            return screen;
        }

        if (await Task.Run(() => cli.Call(rex, RexArgv.Capture(facts.Session, block), standardInput: null, cancellationToken), cancellationToken).ConfigureAwait(false) is { } text)
        {
            return new RexScreen(text);
        }

        // why: a Rex that does not answer says nothing about the block; the socket reads this cancel as a call that took too long (4017, #6261)
        return await Task.Run(() => cli.Answers(rex, cancellationToken), cancellationToken).ConfigureAwait(false) ? null : throw new OperationCanceledException("Rex did not answer");
    }

    // The wait after a capture; null while the pane is off screen.
    private TimeSpan? Wait(TimeSpan? echo) => (PaneAttention)Volatile.Read(ref _attention) switch
    {
        PaneAttention.Focused => echo ?? _focused,
        PaneAttention.Visible => echo ?? _visible,
        PaneAttention.Hidden => null,
        _ => null,
    };

    // why: keys that come faster than captures would keep Rex reading without a pause: a capture leaves it half as long as the last one took
    private async Task Breathe(long ended, TimeSpan took, CancellationToken cancellationToken)
    {
        var left = took == TimeSpan.Zero ? TimeSpan.Zero : (took / 2) - clock.GetElapsedTime(ended);
        if (left > TimeSpan.Zero)
        {
            await Task.Delay(left, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    // Until a wake or the end of the wait. True: capture; false: only the shown rows may have changed.
    private async Task<bool> Rest(long ended, TimeSpan? wait, CancellationToken cancellationToken)
    {
        var left = wait - clock.GetElapsedTime(ended);
        if (left <= TimeSpan.Zero)
        {
            return true;
        }

        using var due = new CancellationTokenSource(left ?? Timeout.InfiniteTimeSpan, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, due.Token);
        try
        {
            _ = await _wake.Reader.ReadAsync(either.Token).ConfigureAwait(false);
            return Volatile.Read(ref _look) == 1;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return true;
        }
    }

    private void Look()
    {
        Volatile.Write(ref _look, 1);
        _ = _wake.Writer.TryWrite(item: true);
    }
}
