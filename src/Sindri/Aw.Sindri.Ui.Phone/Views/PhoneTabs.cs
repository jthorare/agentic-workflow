using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The ordered slots of the bar. Feature modules can supply a slot's model and view.</summary>
internal static class PhoneTabs
{
    internal static IReadOnlyList<PhoneTabKind> All => PhoneTabRegistry.Shared.BuildAll(
    [
        new("Boards", Boards, static () => new BoardsView(), PhoneIcons.Boards) { Id = PhoneTabId.Boards },
        Placeholder(PhoneTabId.Projects, "Projects", PhoneIcons.Projects),
        Placeholder(PhoneTabId.Reviews, "Reviews", PhoneIcons.Reviews),
        new("Needs You", static c => c.NeedsYou.Tab = new NeedsYouViewModel(c.Api, c.Address, c.Owner, c.Clock, c.Snapshots),
            static () => new NeedsYouView(), PhoneIcons.NeedsYou) { Id = PhoneTabId.NeedsYou },
        new("Mate", Mate, static () => new PhoneMateView(), PhoneIcons.Mate) { Id = PhoneTabId.Mate, Beside = static () => new MateRowView() },
        new("Wall", static c => Offer(Wall(c), c), static () => new PhoneWallView(), PhoneIcons.LiveWall) { Id = PhoneTabId.Wall },
        new("Usage", static c => new UsageViewModel(c.Api, c.Address, c.Clock, Sessions(c), () => c.Select(PhoneTabId.Wall), c.Snapshots),
            static () => new UsageView(), PhoneIcons.Usage) { Id = PhoneTabId.Usage },
    ]);

    private static PhoneTabKind Placeholder(PhoneTabId id, string label, string icon) =>
        new(label, static _ => new PendingTab(), () => new TextBlock
        {
            Text = $"{label} is available on your computer. Phone support is coming soon.",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(16),
        }, icon)
        { Id = id };

    private static MateTab Mate(PhoneTabContext context)
    {
        var tab = MateTab.For(context);
        context.MateRequested = tab.AcceptHandoff;
        return tab;
    }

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
        context.StartRequested = (repo, prompt) =>
        {
            form.Prefill(repo, prompt);
            context.Show(new PhonePage(StartWords.Title, form.Opened(), static () => new StartView()) { Closes = true });
        };
        wall.StartAgent = new PhoneCommand(() => context.OpenStartAgent());
        return wall;
    }

    private static PhoneWallViewModel Wall(PhoneTabContext context) => PhoneWallViewModel.For(context, (title, target) =>
        context.Show(new PhonePage(title, SessionTab.For(context, target), static () => new SessionPageView())));

    private static BoardsViewModel Boards(PhoneTabContext context)
    {
        var boards = new BoardsViewModel(context.Api, context.Address, new BoardDoors(Sessions(context), context.NeedsYou)
        {
            Gate = context.BiometricGate,
            Review = context.OpenReview,
            // why: until the Reviews tab takes a pull request, a button that leads there would show an empty tab
            CanReview = () => context.ReviewRequested is not null,
            Mate = context.OpenMateWithPrompt,
            Explain = error => context.FeatureMismatch(status: null, error.Code, "this board action") ?? error.Message,
        }, context.Clock, context.Snapshots, context.Boards);
        context.BoardRequested = boards.Request;
        return boards;
    }

    // why: a card and a stopped agent open a terminal, and the view models know neither terminals nor views (ARCH-CYCLE-001)
    private static Action<string, WallTarget> Sessions(PhoneTabContext context)
    {
        Func<WallTarget, IWallTerminal>? open = null;
        // why: the session's page holds its terminal too, so only a session without a chat opens the terminal alone
        return (title, target) => context.Show(target.HasChat
            ? new PhonePage(title, SessionTab.For(context, target), static () => new SessionPageView())
            : new PhonePage(title, new TerminalSheet(() => (open ??= PhoneTerminal.For(context))(target)), static () => new TerminalSheetView()));
    }
}
