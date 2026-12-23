using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The tabs of a connected computer, in the order of the bar. A new tab is one line here.</summary>
internal static class PhoneTabs
{
    internal static IReadOnlyList<PhoneTabKind> All { get; } =
    [
        new("Boards", static c => new BoardsViewModel(c.Api, c.Address), static () => new BoardsView(), PhoneIcons.Boards),
        new("Wall", PhoneWallViewModel.For, static () => new PhoneWallView(), PhoneIcons.LiveWall),
        new("Needs You", static c => new NeedsYouViewModel(c.Api, c.Address, c.Owner, c.Clock), static () => new NeedsYouView(), PhoneIcons.NeedsYou),
        new("Usage", static c => new UsageViewModel(c.Api, c.Address), static () => new UsageView(), PhoneIcons.Usage),
        new("Mate", PhoneMateViewModel.For, static () => new PhoneMateView(), PhoneIcons.Mate),
    ];
}
