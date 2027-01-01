using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

// A link that comes back while another page stands over the tabs waits for them: a tab that isn't on screen can't be measured, and would dial for an old width.
internal sealed partial class HomeViewModel
{
    private bool _up;   // the tabs know that the link is up

    /// <summary>Sets a value indicating whether another page stands over the tabs.</summary>
    internal bool IsCovered { private get; set; }

    /// <summary>Gets a value indicating whether the tabs are just coming on the screen: no finger is on them yet, and nobody saw the banner.</summary>
    internal bool IsComingUp { get; private set; }

    /// <summary>Follows the link as the tabs come on the screen.</summary>
    /// <param name="state">The link.</param>
    internal void ComeUp(LinkState state)
    {
        IsComingUp = true;
        Follow(state);
        IsComingUp = false;
    }

    private void Tell()
    {
        var up = Reached();
        var live = up && !_away;
        if (live)
        {
            // why: a page that was folded while it was off the screen would still count the old width, and dial for it
            LayOut();
        }

        TellPages(live, waiting: !up && !_away && _state.Phase != LinkPhase.Idle);
    }

    // A sheet covers the tabs, so the tab under it is not seen.
    private void TellPages(bool live, bool waiting)
    {
        foreach (var page in Pages)
        {
            var seen = Sheet is null && page.IsShown;
            page.Model.Reachable(live);
            page.Model.Keep(waiting && seen);
            page.Tell(live && seen);
        }

        Sheet?.Model.Keep(waiting);
        Sheet?.Tell(live);
    }

    private bool Reached() => _up = IsLive && (_up || !IsCovered);
}
