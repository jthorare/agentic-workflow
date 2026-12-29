namespace Aw.Sindri.Ui.Phone.ViewModels;

// What is read when something changed, and for which page.
internal sealed partial class HomeViewModel
{
    // a read left out the tab under a sheet
    private bool _missed;

    // How far the page the live reads follow holds. It is read whichever tab shows: its badge counts it. The tab that shows is read with it; when only that read
    // fails, it is made again alone, so a board that can't be read holds up no question.
    private async Task<long> ReadAll()
    {
        if (Pages.FirstOrDefault(static p => p.Model.Head is not null) is not { } followed)
        {
            return 0;
        }

        await followed.Model.Reload.Fresh().ConfigureAwait(true);
        if (Shown != followed && Sheet is not null)
        {
            _missed = true;   // why: a sheet covers that tab, so it is read when the sheet goes
        }
        else if (Shown != followed)
        {
            await ReadShown().ConfigureAwait(true);
            if (followed.Model.Problem is null && Shown?.Model.Problem is not null)
            {
                _live?.Retry(RetryShown);
            }
        }

        // why: after a failed read the head is an older read's: the stream would open behind a page that nothing reads again until an event comes
        return followed.Model.Problem is null ? followed.Model.Head ?? 0 : LiveReads.NotRead;
    }

    private PhonePage? Shown => Pages.FirstOrDefault(static p => p.IsShown);

    private Task ReadShown()
    {
        _missed = false;
        return Shown?.Model.Reload.Fresh() ?? Task.CompletedTask;
    }

    // Someone may have read it meanwhile, or gone to another tab.
    private async Task<bool> RetryShown()
    {
        if (Sheet is not null)
        {
            _missed = true;
            return true;
        }

        if (Shown?.Model.Problem is not null)
        {
            await ReadShown().ConfigureAwait(true);
        }

        return Shown?.Model.Problem is null;
    }

    // Closes the sheet and reads what was left unread under it.
    private void Uncover()
    {
        Sheet = null;
        if ((_missed || Shown?.Model.ReadsOnReturn == true) && IsLive && !_away)
        {
            _ = CatchUp();
        }
    }

    private async Task CatchUp()
    {
        await ReadShown().ConfigureAwait(true);
        if (Shown?.Model.Problem is not null)
        {
            _live?.Retry(RetryShown);
        }
    }

    // A tab also reads when it comes up. After a change that a sheet covered, a read that still runs from before is not enough.
    private void Refresh()
    {
        if (!IsLive)
        {
            return;
        }

        if (_missed)
        {
            _ = CatchUp();
        }
        else
        {
            Shown?.Model.Reload.Execute(parameter: null);
        }
    }
}
