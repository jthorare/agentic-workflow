using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

// What the page over the tabs hears of the link, beside the tabs.
internal sealed partial class HomeViewModel
{
    // A page that came over the tabs reads, or hears that no read is coming.
    private void Greet(IPhoneTab? page)
    {
        if (IsLive)
        {
            page?.Reload.Execute(parameter: null);
        }
        else if (NoReadSoon)
        {
            page?.LinkGaveUp();
        }
    }

    // why: a link that keeps trying never reads as failed, so one that has been away for long counts too
    private bool NoReadSoon => _state.Phase == LinkPhase.Failed || (_banner.Late && !IsLive);

    // why: this also runs at each second of the banner's countdown, so what it tells the pages must be safe to repeat
    private void AwayForLong()
    {
        if (NoReadSoon)
        {
            GiveUp();
        }

        Redraw();
    }

    private void GiveUp()
    {
        foreach (var page in Pages)
        {
            page.Model.LinkGaveUp();
        }

        Sheet?.Model.LinkGaveUp();
    }
}
