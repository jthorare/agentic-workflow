namespace Aw.Sindri.Ui.ViewModels.Components;

/// <summary>Reads something again every few seconds while its page is shown; a second watch of a running one does nothing.</summary>
/// <param name="clock">The time between reads.</param>
internal sealed class PageWatch(TimeProvider clock)
{
    private static readonly TimeSpan _every = TimeSpan.FromSeconds(5);

    private bool _watching;

    internal async Task Run(Func<bool> shown, Func<CancellationToken, Task> read, CancellationToken cancellationToken)
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        try
        {
            while (shown())
            {
                await Task.Delay(_every, clock, cancellationToken).ConfigureAwait(true);
                if (shown())
                {
                    await read(cancellationToken).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            _watching = false;
        }
    }
}
