using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The Notifications page.</summary>
internal sealed partial class PhoneScreens
{
    /// <summary>Gets what keeps the computers in step with the switch.</summary>
    internal NoticeSender Notices { get; }

    private Task OpenNotices()
    {
        var page = new NoticesViewModel(new NoticeActions(Notices.TurnOn, Notices.TurnOff, Notices.TellAll, _ports.System.OpenSettings, ShowComputers));
        page.Show(Notices.IsOn, NoticePermission.NotAsked, NoticeRows());
        Open(page);
        return ShowNotices();
    }

    // Asked of the phone each time: the person may have changed it in Settings.
    private async Task ShowNotices()
    {
        if (_opened is NoticesViewModel page)
        {
            var permission = await Notices.Permission().ConfigureAwait(true);
            page.Show(Notices.IsOn, permission, NoticeRows(), _book.Data.Computers.Any(c => Notices.FaultOf(c.Computer.Id) is not null));
        }
    }

    private void NoticesMoved()
    {
        Fill();
        _ = ShowNotices();
    }

    private IReadOnlyList<NoticeRow> NoticeRows() =>
        [.. _book.Data.Computers.Select(saved => new NoticeRow(saved.Computer.Name, PhoneLabels.NoticeLine(Notices.IsOn, saved.HasAddress, Notices.FaultOf(saved.Computer.Id))))];
}
