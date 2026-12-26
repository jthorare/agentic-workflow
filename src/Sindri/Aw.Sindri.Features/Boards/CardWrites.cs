using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card write a workflow makes right after other writes.</summary>
internal static class CardWrites
{
    /// <summary>How often a write is tried while the views are behind.</summary>
    internal const int Tries = 5;

    private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan _longestPause = TimeSpan.FromSeconds(5);

    /// <summary>Makes the write, again while the views aren't ready for it.</summary>
    /// <typeparam name="T">What the write gives.</typeparam>
    /// <param name="write">The write.</param>
    /// <param name="time">Paces the tries.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The write's result, or its last refusal.</returns>
    internal static async ValueTask<Result<T>> WhenViewsAreReady<T>(Func<CancellationToken, ValueTask<Result<T>>> write, TimeProvider time, CancellationToken cancellationToken)
    {
        // why: right after a start the views can be behind for a moment. A rebuild after a restart takes longer than any count of tries, and it ends by itself, so it is
        // waited out (issue 6560); a stop of Sindri ends the wait and the activity runs again. Any other refusal (hands-off, removed, stalled) is final.
        var behind = 0;
        var pause = _pause;
        while (true)
        {
            var written = await write(cancellationToken).ConfigureAwait(false);
            if (!written.IsError || (!Is(written.Error.Code, SindriErrors.ViewsRebuilding) && (!Is(written.Error.Code, SindriErrors.ViewsBehind) || ++behind == Tries)))
            {
                return written;
            }

            await Task.Delay(pause, time, cancellationToken).ConfigureAwait(false);
            pause = TimeSpan.FromTicks(Math.Min((pause + _pause).Ticks, _longestPause.Ticks));
        }
    }

    private static bool Is(string code, ErrorDefinition error) => string.Equals(code, error.Code, StringComparison.Ordinal);
}
