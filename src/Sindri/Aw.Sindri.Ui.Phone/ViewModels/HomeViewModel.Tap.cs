namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a tap on a notification asks of the tabs.</summary>
internal sealed partial class HomeViewModel
{
    /// <summary>Gets a value indicating whether a tab holds typed text that is not sent.</summary>
    internal bool HoldsText => Pages.Any(static p => p.Model.HoldsText);

    /// <summary>Gets a value indicating whether Needs You is what the person sees.</summary>
    internal bool ShowsNeedsYou => Sheet is null && Pages.Any(static p => p.IsShown && p.Model is NeedsYouViewModel);

    /// <summary>Goes to Needs You. A page that lies over the tabs is closed; the tabs keep what was typed in them.</summary>
    internal void ShowNeedsYou()
    {
        if (Pages.FirstOrDefault(static p => p.Model is NeedsYouViewModel) is { } page)
        {
            (Sheet, Tab) = (null, page.Label);
        }
    }
}
