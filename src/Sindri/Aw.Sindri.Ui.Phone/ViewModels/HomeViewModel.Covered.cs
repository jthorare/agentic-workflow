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

    private bool Reached() => _up = IsLive && (_up || !IsCovered);
}
