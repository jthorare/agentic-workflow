namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The Notifications page.</summary>
internal sealed partial class PhoneScreens
{
    /// <summary>Gets what keeps the computers in step with their switches.</summary>
    internal NoticeSender Notices { get; }

    private Task OpenNotices()
    {
        var page = new NoticesViewModel(Notices.TellAll, _ports.System.OpenSettings, ShowComputers);
        page.Show(Notices.IsRefused, NoticeRows(), Notices.CanTryAgain);
        Open(page);
        return ShowNotices();
    }

    // Asked of the phone each time: the person may have changed it in Settings.
    private async Task ShowNotices()
    {
        await Notices.Check().ConfigureAwait(true);
        Fill();
        if (_opened is NoticesViewModel page)
        {
            page.Show(Notices.IsRefused, NoticeRows(), Notices.CanTryAgain);
        }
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
            new PhoneCommand(() => Notices.Toggle(saved.Computer.Id)))
        { IsFault = Notices.FaultOf(saved.Computer.Id) is not null || saved is { WantsNotices: true, AddressConfirmed: true, LacksAppleKey: true } })];
}
