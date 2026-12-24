using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

#pragma warning disable MA0182 // why: the iPhone head makes it, which the analyzer cannot see
/// <summary>
/// Decides when the app switcher's cover is up. It goes up as the app leaves, before anything else, because the app draws no frame there. It comes
/// down only after a frame with the returned page has been drawn, and only if the app didn't leave again in the meantime. A frame that fails is asked
/// for again at the next refresh. It has no time limit: without that frame the old page is what lies under it. Use it on the UI thread only.
/// </summary>
/// <param name="surface">The head's cover.</param>
/// <param name="drawn">Asks for a frame of what the app shows now; ends when that frame has been drawn.</param>
internal sealed class SwitcherCover(ICoverSurface surface, Func<Task> drawn)
{
    private int _leaves;
    private int? _uncovering;
    private bool _up;

    /// <summary>The app left the screen.</summary>
    /// <param name="leave">The app's own leaving.</param>
    /// <returns>The task of <paramref name="leave"/>.</returns>
    internal Task Leave(Func<Task> leave)
    {
        _leaves++;
        surface.EndEditing();
        if (!_up)
        {
            surface.Raise();
            _up = true;
        }

        return leave();
    }

    /// <summary>The app is back on the screen.</summary>
    /// <param name="back">The app's own return. The page to show is set when it hands back its task; the task itself may take much longer.</param>
    /// <returns>Ends when the return ended and, unless another call already sees to it, the cover is down or the app left again. It fails as soon as either of them fails.</returns>
    internal async Task Return(Func<Task> back)
    {
        var leave = _leaves;
        var returned = back();
        if (!_up || returned.IsFaulted || _uncovering == leave)
        {
            await returned.ConfigureAwait(true);
            return;
        }

        // why: each as it ends: a return that fails must be told even when no frame ever comes
        await foreach (var done in Task.WhenEach(Uncover(leave), returned).ConfigureAwait(true))
        {
            await done.ConfigureAwait(true);
        }
    }

    // why: a failed frame left alone would be a blank screen that takes no touch until the person left the app again
    private async Task Uncover(int leave)
    {
        _uncovering = leave;
        while (leave == _leaves)
        {
            var frame = drawn();
            await frame.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

            // why: a drawn frame reaches the glass at a refresh after it, and a failed one is asked for again no sooner than that
            await surface.NextTick().ConfigureAwait(true);
            if (leave == _leaves && frame.IsCompletedSuccessfully)
            {
                surface.Lower();
                _up = false;
                return;
            }
        }
    }
}
#pragma warning restore MA0182
