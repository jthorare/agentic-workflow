using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The tabs of a connected computer, in the order of the bar. A new tab is one line here.</summary>
internal static class PhoneTabs
{
    internal static IReadOnlyList<PhoneTabKind> All { get; } =
    [
        new("Boards", Boards, static () => new BoardsView(), PhoneIcons.Boards),
        new("Needs You", static c => c.NeedsYou.Tab = new NeedsYouViewModel(c.Api, c.Address, c.Owner, c.Clock) { ShowChat = (title, target) => Talk(c, title, target) }, static () => new NeedsYouView(), PhoneIcons.NeedsYou),
        new("Wall", static c => Offer(Wall(c), c), static () => new PhoneWallView(), PhoneIcons.LiveWall),
        new("Mate", MateTab.For, static () => new PhoneMateView(), PhoneIcons.Mate) { Beside = static () => new MateRowView() },
        new("Usage", static c => new UsageViewModel(c.Api, c.Address, c.Clock, c.Uses24HourClock), static () => new UsageView(), PhoneIcons.Usage),
    ];

    // why: the form and the wall don't know each other (ARCH-CYCLE-001): a start says the session's name, and the wall follows it
    internal static PhoneWallViewModel Offer(PhoneWallViewModel wall, PhoneTabContext context)
    {
#pragma warning disable CA2000 // why: the form lasts as long as the tabs; disposing it only says that it left the screen
        var form = StartViewModel.For(context, (session, onScreen) =>
        {
            // why: somebody who left the form is doing something else; the wall keeps what they look at
            if (onScreen)
            {
                wall.Follow(session);
                context.BringUp(wall);
            }
        });
#pragma warning restore CA2000
        wall.StartAgent = new PhoneCommand(() => context.Show(new PhonePage(StartWords.Title, form.Opened(), static () => new StartView()) { Closes = true }));
        return wall;
    }

    private static PhoneWallViewModel Wall(PhoneTabContext context) => PhoneWallViewModel.For(context, (title, target) => Talk(context, title, target));

    // the page of one session, over the tabs
    private static void Talk(PhoneTabContext context, string title, WallTarget target) =>
        context.Show(new PhonePage(title, SessionTab.For(context, target), static () => new SessionPageView()));

    // why: the chat's own store, so removing the computer removes these files too. A phone without a folder keeps nothing
    private static CardChatMemory? CardMemory(PhoneTabContext context, string card) => context.ChatFolder is { } root
        ? new CardChatMemory(ChatFile.Card(root, context.Computer.Id.Value, card))
        : null;

    // why: a card opens a terminal, and the view models know neither terminals nor views (ARCH-CYCLE-001)
    private static BoardsViewModel Boards(PhoneTabContext context)
    {
        Func<WallTarget, IWallTerminal>? open = null;
        // why: once for the tab, not once for each of its cards
        if (context.ChatFolder is { } root)
        {
            ChatFile.Sweep(root, context.Clock);
        }

        // why: the session's page holds its terminal too, so only a session without a chat opens the terminal alone
        void Terminal(string title, WallTarget target) => context.Show(target.HasChat
            ? new PhonePage(title, SessionTab.For(context, target), static () => new SessionPageView())
            : new PhonePage(title, new TerminalSheet(() => (open ??= PhoneTerminal.For(context))(target)), static () => new TerminalSheetView()));
        return new(context.Api, context.Address, new BoardDoors(Terminal, context.NeedsYou) { CardMemory = card => CardMemory(context, card) }, context.Clock);
    }
}
