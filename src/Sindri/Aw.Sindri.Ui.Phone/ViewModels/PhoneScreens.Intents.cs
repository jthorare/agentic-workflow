using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed partial class PhoneScreens
{
    internal async Task OpenIntent(IntentTarget target, Func<bool> stillOpen)
    {
        var saved = _book.Data.Computers.FirstOrDefault(c => string.Equals(c.Computer.Id.Value, target.ComputerId, StringComparison.Ordinal));
        if (saved is null || !saved.HasKey)
        {
            ShowComputers();
            return;
        }

        if (!HasLinkTo(saved.Computer.Id))
        {
            await Start(saved.Computer, _session.Connect).ConfigureAwait(true);
        }

        if (!stillOpen() || Screen is not HomeViewModel home || home.Computer.Id != saved.Computer.Id || !home.IsLive)
        {
            return;
        }

        await ShowIntent(home, target, stillOpen).ConfigureAwait(true);
    }

    // why: tabs that show only what was kept have no link yet, and what the intent asks for needs one
    private bool HasLinkTo(ComputerId id) => Screen is HomeViewModel current && current.Computer.Id == id && (current.IsLive || _session.WasConnected);

    private async Task ShowIntent(HomeViewModel home, IntentTarget target, Func<bool> stillOpen)
    {
        var tab = target.ForegroundReason == "start_agent" ? "Wall" : target.TargetTab switch
        {
            "mate" => "Mate",
            "needs_you" => "Needs You",
            _ => "Boards",
        };
        var page = home.Pages.FirstOrDefault(p => string.Equals(p.Label, tab, StringComparison.Ordinal));
        if (page is null)
        {
            return;
        }

        home.CloseSheet.Execute(parameter: null);
        home.Tab = tab;
        await SelectTarget(page, target.TargetId, () => stillOpen() && Screen == home && page.IsShown).ConfigureAwait(true);
    }

    private static async Task SelectTarget(PhonePage page, string? id, Func<bool> stillHere)
    {
        switch (page.Model)
        {
            case { StartAgent: { } start }:
                start.Execute(parameter: null);
                break;
            case BoardsViewModel boards when id is not null:
                await boards.Pick(id).ConfigureAwait(true);
                break;
            case NeedsYouViewModel inbox when id is not null:
                await inbox.Load().ConfigureAwait(true);
                if (stillHere() && inbox.Cards.Any(c => string.Equals(c.Id, id, StringComparison.Ordinal)))
                {
                    inbox.Panes.Seek(id);
                }

                break;
            default:
                break;
        }
    }
}
