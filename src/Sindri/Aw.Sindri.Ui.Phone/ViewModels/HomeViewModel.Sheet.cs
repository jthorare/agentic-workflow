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
        else if (_state.Phase == LinkPhase.Failed)
        {
            page?.LinkGaveUp();
        }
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
