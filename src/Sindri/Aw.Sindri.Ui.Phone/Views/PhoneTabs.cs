using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The tabs of a connected computer, in the order of the bar. A new tab is one line here.</summary>
internal static class PhoneTabs
{
    internal static IReadOnlyList<PhoneTabKind> All { get; } =
    [
        new("Boards", static c => new BoardsViewModel(c.Api, c.Address), static () => new BoardsView()),
        new("Wall", PhoneWallViewModel.For, static () => new PhoneWallView()),
        new("Needs You", static c => new NeedsYouViewModel(c.Api, c.Address, c.Owner), static () => new NeedsYouView()),
    ];
}
