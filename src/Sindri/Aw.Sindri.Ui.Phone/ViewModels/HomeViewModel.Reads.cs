using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// When the tabs are read: as the link comes up, after an event that can change one, and as a tab comes up whose last read is no longer good.
/// </summary>
internal sealed partial class HomeViewModel
{
    private long _heard;   // the last event that made the tabs read
    private bool _lags;    // the last reads were behind it

    // The page whose reads say how far they reach. It is read whichever tab shows: its badge counts it.
    private PhonePage? Followed => Pages.FirstOrDefault(static p => p.Model.Head is not null);

    private bool Hears(EventView heard)
    {
        var (followed, shown, concerns) = (Followed, Shown, false);
        foreach (var page in Pages)
        {
            if (heard.Sequence > page.HoldsTo && page.Model.Follows(heard.Type))
            {
                page.IsStale = true;
                concerns |= page == followed || page == shown;
            }
        }

        if (concerns)
        {
            _heard = Math.Max(_heard, heard.Sequence);
        }

        return concerns;
    }

    // why: the stream was away, so an event may have gone by unheard; another Sindri may even count from the start again
    private void Missed()
    {
        (_heard, _lags) = (0, false);
        foreach (var page in Pages)
        {
            (page.IsStale, page.HoldsTo) = (true, 0);
        }
    }

    // The tab that shows is read beside the followed one, so neither waits for the other. When only its read fails, it is made again alone, so a board that
    // can't be read holds up no question.
    private async Task<long> ReadAll()
    {
        if (Followed is not { } followed)
        {
            return 0;
        }

        var following = Read(followed);
        if (_lags)
        {
            // why: the views were behind the event, and a page read beside the one that says so could miss it again
            await following.ConfigureAwait(true);
        }

        var shown = Shown == followed ? null : Shown;
        await Task.WhenAll(following, shown is { IsStale: true } ? Read(shown) : Task.CompletedTask).ConfigureAwait(true);
        if (followed.Model.Problem is not null)
        {
            // why: after a failed read the head is an older read's: the stream would open behind a page that nothing reads again until an event comes
            return LiveReads.NotRead;
        }

        followed.HoldsTo = followed.Model.Head ?? 0;
        _lags = followed.HoldsTo < _heard;
        if (shown is not null)
        {
            Settle(shown);
        }

        return followed.HoldsTo;
    }

    // What the read of the other tab was worth, now that the followed one said how far Sindri's views are.
    private void Settle(PhonePage shown)
    {
        if (shown.Model.Problem is not null)
        {
            _live?.Retry(RetryShown);
        }
        else if (_lags)
        {
            shown.IsStale = true;
        }
        else
        {
            shown.HoldsTo = Math.Max(shown.HoldsTo, _heard);
        }
    }

    // An event that comes while the read is under way marks the page again.
    private async Task Read(PhonePage page)
    {
        page.IsStale = false;
        var began = Clock.GetTimestamp();
        await page.Model.Reload.Fresh().ConfigureAwait(true);
        (page.IsStale, page.ReadAt) = (page.IsStale || page.Model.Problem is not null, began);
    }

    // Someone may have read it meanwhile, or gone to another tab.
    private async Task<bool> RetryShown()
    {
        if (Shown is { Model.Problem: not null } shown)
        {
            await Read(shown).ConfigureAwait(true);
        }

        return Shown?.Model.Problem is null;
    }

    // A tab reads when it comes up, unless what it holds is still good.
    private void Refresh()
    {
        if (IsLive && Shown is { } shown && !IsGood(shown))
        {
            _ = Read(shown);
        }
    }

    private bool IsGood(PhonePage page) => !page.IsStale && page.Model.Problem is null && Clock.GetElapsedTime(page.ReadAt) < page.Model.GoodFor;
}
