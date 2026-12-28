namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The gate of a followed view that changes slowly and is slow to read (the setup list, the Linear changes; #2775). A round reads the view on a new connection,
/// after an event that can change it, while its page is shown, or when <paramref name="every"/> has passed since its last read; any other round leaves it alone.
/// An event heard while the views are behind stays unread, so the view is read again once they caught up.
/// </summary>
/// <param name="health">The connection, the events heard and the background reads' turns.</param>
/// <param name="clock">The clock behind <paramref name="every"/>.</param>
/// <param name="heard">How many events that can change the view the stream has carried.</param>
/// <param name="shown">True while the view's page is the one shown: every round reads it, at once.</param>
/// <param name="every">The longest time between two reads while events arrive.</param>
internal sealed class SlowFollow(HealthViewModel health, TimeProvider clock, Func<long> heard, Func<bool> shown, TimeSpan every)
{
    private bool _read;
    private long _seen;
    private Uri? _url;
    private int _connection = -1;
    private DateTimeOffset _at;

    /// <summary>Reads the view when this round is due to.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="read">Reads the view; true when the answer was shown.</param>
    /// <returns>A task that completes when the read, if any, has ended.</returns>
    internal async Task Read(Uri url, Func<Task<bool>> read)
    {
        var connection = health.ConnectionEpoch;
        if (!url.Equals(_url) || connection != _connection)
        {
            _read = false;
        }

        var (events, behind, onPage) = (heard(), health.AreViewsBehind, shown());
        if (_read && events == _seen && !onPage && clock.GetUtcNow() - _at < every)
        {
            return;
        }

        if (await health.InTurn(read, onPage).ConfigureAwait(true))
        {
            (_read, _url, _connection, _at) = (true, url, connection, clock.GetUtcNow());
            _seen = behind ? _seen : events;
        }
    }
}
