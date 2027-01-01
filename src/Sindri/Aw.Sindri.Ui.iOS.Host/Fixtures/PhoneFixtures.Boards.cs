using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>A busy board: its columns, a card with everything on it, and each sheet.</summary>
internal static partial class PhoneFixtures
{
    private static Dictionary<string, Func<object>> Mates() =>
        MateFixtures.Screens(static sample => Home(LinkState.Connected(7415), "Mate", new Sample(Mate: sample)));

    private static IEnumerable<KeyValuePair<string, Func<object>>> AllBoards() => Boards().Concat(BoardSheets());

    private static Dictionary<string, Func<object>> Boards() => new(StringComparer.Ordinal)
    {
        ["6k-boards-kanban-open"] = static () => Busy(static b =>
        {
            // why: as on the phone, the view says how wide it is only once it shows; the sample asks for the columns before that
            b.Panes.IsWide = true;
            b.ToggleKanban.Execute(parameter: null);
        }),
        ["6l-boards-stats-urgent"] = static () => Busy(static _ => { }),
        ["6r-boards-removed-finished"] = static () => Busy(static b => b.Past.Execute(parameter: null)),
        ["6s-boards-search-none"] = static () => Busy(static b =>
        {
            b.ToggleSearch.Execute(parameter: null);
            b.Query = "invoice";
        }),
        ["6t-boards-radar-reasons"] = static () => Busy(static b => b.LeftBehind?.Open.Execute(parameter: null)),
    };

    private static Dictionary<string, Func<object>> BoardSheets() => new(StringComparer.Ordinal)
    {
        ["6m-card-lifecycle-steps"] = static () => Busy(static b => b.Panes.Pick("card_1")),
        ["6n-card-proof"] = static () => OnCard(static c => c.Proof),
        ["6n-card-proof-missing"] = static () => OnCard(static c => c.Proof, "no-proof"),
        ["6n-card-proof-picture-failed"] = static () => OnCard(static c => c.Proof, "no-picture"),
        ["6o-card-merge-confirm"] = static () => OnCard(static c => c.Merge),
        ["6o-card-merge-refused"] = static () => OnCard(static c => c.Merge, "no-merge"),
        ["6p-board-settings-bindings"] = static () => Busy(static b => b.Settings.Execute(parameter: null)),
        ["6p-board-settings-archive"] = static () => Busy(static b =>
        {
            b.Settings.Execute(parameter: null);
            ((BoardSettingsSheet?)b.Sheet)?.AskArchive.Execute(parameter: null);
        }),
        ["6p-board-menu"] = static () => Busy(static b => b.More.Execute(parameter: null)),
        ["6p-new-board"] = static () => Busy(static b => b.NewBoard.Execute(parameter: null)),
        ["6q-add-card-sheet"] = static () => Busy(static b =>
        {
            b.AddCard.Execute(parameter: null);
            if (b.Sheet is AddCardSheet sheet)
            {
                sheet.Name = "Show the last export's time on the orders page";
                _ = sheet.MayClose();
            }
        }),
        ["6q-edit-card-sheet"] = static () => OnCard(static c => c.Edit),
        ["6q-link-card-sheet"] = static () => OnCard(static c => c.AddLink),
        ["6q-remove-card-sheet"] = static () => OnCard(static c => c.Remove),
    };

    private static HomeViewModel Busy(Action<BoardsViewModel> then, string answers = "all")
    {
        var home = Home(LinkState.Connected(7415), sample: new Sample(Replies: PhoneCardFixtures.Terminal) { Busy = answers });
        then((BoardsViewModel)home.Pages[0].Model);
        return home;
    }

    private static HomeViewModel OnCard(Func<PhoneBoardCard, PhoneCommand> tap, string answers = "all") => Busy(
        b =>
        {
            b.Panes.Pick("card_1");
            tap(b.Cards.First(static c => string.Equals(c.Id, "card_1", StringComparison.Ordinal))).Execute(parameter: null);
        },
        answers);

    private sealed partial record Sample
    {
        /// <summary>Gets what the busy board answers, or null for the small one.</summary>
        public string? Busy { get; init; }
    }
}
