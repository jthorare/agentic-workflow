using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The tabs of a connected computer, in the order of the bar. A new tab is one line here.</summary>
internal static class PhoneTabs
{
    internal static IReadOnlyList<PhoneTabKind> All { get; } =
    [
        new("Boards", Boards, static () => new BoardsView(), PhoneIcons.Boards),
        new("Needs You", static c => c.NeedsYou.Tab = new NeedsYouViewModel(c.Api, c.Address, c.Owner, c.Clock), static () => new NeedsYouView(), PhoneIcons.NeedsYou),
        new("Wall", Wall, static () => new PhoneWallView(), PhoneIcons.LiveWall),
        new("Mate", MateTab.For, static () => new PhoneMateView(), PhoneIcons.Mate) { Beside = static () => new MateRowView() },
        new("Usage", static c => new UsageViewModel(c.Api, c.Address, c.Clock), static () => new UsageView(), PhoneIcons.Usage),
    ];

    private static PhoneWallViewModel Wall(PhoneTabContext context) => PhoneWallViewModel.For(context, (title, target) =>
        context.Show(new PhonePage(title, SessionTab.For(context, target), static () => new SessionPageView())));

    // why: a card opens a terminal, and the view models know neither terminals nor views (ARCH-CYCLE-001)
    private static BoardsViewModel Boards(PhoneTabContext context)
    {
        Func<WallTarget, IWallTerminal>? open = null;
        // why: the session's page holds its terminal too, so only a session without a chat opens the terminal alone
        void Terminal(string title, WallTarget target) => context.Show(target.HasChat
            ? new PhonePage(title, SessionTab.For(context, target), static () => new SessionPageView())
            : new PhonePage(title, new TerminalSheet(() => (open ??= PhoneTerminal.For(context))(target)), static () => new TerminalSheetView()));
        return new(context.Api, context.Address, new BoardDoors(Terminal, context.NeedsYou), context.Clock);
    }
}
