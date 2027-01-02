using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The Notifications page.</summary>
internal sealed partial class PhoneScreens
{
    /// <summary>Gets what keeps the computers in step with their switches.</summary>
    internal NoticeSender Notices { get; }

    private Task OpenNotices()
    {
        var page = new NoticesViewModel(Notices.TellAll, _ports.System.OpenSettings, ShowComputers,
            new NoticeChoices(Notices.Choose, AllowMateReplies))
        {
            IsLoading = true,
        };
        page.Choices.Show(_book.Data);
        Open(page);
        return ShowNotices();
    }

    // Asked of the phone each time: the person may have changed it in Settings.
    private async Task ShowNotices()
    {
        await Notices.Check().ConfigureAwait(true);
        var open = await _ports.Notices.ShowsWhenLocked().ConfigureAwait(true);
        Fill();
        if (_opened is NoticesViewModel page)
        {
            (page.IsLoading, page.ShowsWhenLocked) = (false, open);
            page.Choices.Show(_book.Data);
            page.Show(Notices.IsRefused, NoticeRows(), Notices.CanTryAgain);
        }
    }

    // why: with the lock on, this lets a reply leave without Sindri's own check. iOS still asks for the phone's owner.
    private async Task AllowMateReplies()
    {
        var on = !_book.Data.MateReplies;
        if (!on || await _ports.Lock.Unlock(UnlockMethod.Biometrics, PhoneLabels.AllowMateReplies, CancellationToken.None).ConfigureAwait(true))
        {
            _book.NoteMateReplies(on);
            _ports.Notices.Offer(NoticeCategories.For(_book.Data));
        }

        await ShowNotices().ConfigureAwait(true);
    }

    private void NoticesMoved() => _ = ShowNotices();

    private string NoticesLine() => (_book.Data.Computers.Any(static c => c.WantsNotices), Notices.IsRefused) switch
    {
        (false, _) => "Off",
        (true, true) => "Blocked",
        _ => "On",
    };

    private IReadOnlyList<NoticeRow> NoticeRows() =>
        [.. _book.Data.Computers.Select(saved => new NoticeRow(
            saved.Computer.Id,
            saved.Computer.Name,
            PhoneLabels.NoticeLine(saved, Notices.FaultOf(saved.Computer.Id)),
            saved.WantsNotices,
            new PhoneCommand(() => Notices.Toggle(saved.Computer.Id))))];
}
