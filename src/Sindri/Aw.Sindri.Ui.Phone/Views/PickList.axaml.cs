using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The list beside the picked item.</summary>
internal sealed partial class PickList : UserControl
{
    // The width from which a list and the picked item sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    // The height of a button.
    private const double Tap = 44;

    public PickList()
    {
        InitializeComponent();
    }

    /// <summary>Tells a tab's list how wide its view is, and picks the item a person works in, so that opening the phone shows that one.</summary>
    /// <param name="view">The tab's view.</param>
    /// <param name="parts">What it draws the list and the item with.</param>
    /// <param name="panes">The tab's list, once the view has its model.</param>
    internal static void Follow(Control view, PickListParts parts, Func<ListDetail?> panes)
    {
        void Reach() => PickList.Reach(parts, panes());

        // why: noted while scrolling, because by the time the size change is told the cards are laid out for the new width, and other ones are in view
        string? inFront = null;
        view.SizeChanged += (_, e) =>
        {
            Fit(view, Reach, panes(), e.NewSize.Width, inFront);
            inFront = e.NewSize.Width < Wide ? inFront : null;
        };
        view.DataContextChanged += (_, _) =>
        {
            panes()?.BringUp = () => BringUp(view, Reach, panes(), closed: false);
            Fit(view, Reach, panes(), view.Bounds.Width, inFront);
        };
        view.AddHandler(
            ScrollViewer.ScrollChangedEvent,
            (_, e) =>
            {
                if (e.OffsetDelta.Y != 0 && panes() is { IsWide: false } list && view.Bounds.Width < Wide)
                {
                    inFront = InFront(view, parts.Stacked, list);
                }
            },
            RoutingStrategies.Bubble);
        view.AddHandler(
            GotFocusEvent,
            (_, e) =>
            {
                // why: a card's page also shows its question, which is an item of Needs You and not of this list
                if (e.Source is StyledElement { DataContext: IListed item } && panes()?.Holds(item.Id) == true)
                {
                    inFront = null;
                    panes()?.Pick(item.Id);
                }
            },
            RoutingStrategies.Bubble);
        OpenAtTop(parts.Side, parts.Beside);
    }

    // why: another item scrolled down shows its buttons without its title; the same item in new words stays where it was
    private static void OpenAtTop(ScrollViewer side, ItemsControl shown)
    {
        string? last = null;
        shown.ContainerPrepared += (_, e) =>
        {
            if (shown.Items[e.Index] is IListed item && !string.Equals(item.Id, last, StringComparison.Ordinal))
            {
                (last, side.Offset) = (item.Id, default);
            }
        };
    }

    private static void Fit(Control view, Action reach, ListDetail? panes, double width, string? inFront)
    {
        if (panes is null || width <= 0 || panes.IsWide == (width >= Wide))
        {
            return;
        }

        // Opened: a person who only scrolled goes on with the card they had in front of them. One who types stays with that card.
        if (panes is { IsWide: false, IsPage: false } && inFront is not null && !IsTyping(view))
        {
            panes.Lead(inFront);
        }

        KeptTyping.Across(view, () => panes.IsWide = width >= Wide, reach);
        BringUp(view, reach, panes, closed: !panes.IsWide);
    }

    // why: the item has its place only after the next layout
    private static void BringUp(Control view, Action reach, ListDetail? panes, bool closed) => Dispatcher.UIThread.Post(
        () =>
        {
            reach();
            if (panes is not null && Place(view, panes) is { } place)
            {
                Bring(view, place, closed);
            }
        },
        DispatcherPriority.Background);

    // Makes the picked item's row, or its card between the others, when it is so far from what shows that the list has not made it.
    private static void Reach(PickListParts parts, ListDetail? panes)
    {
        if (panes?.Picked is not { } picked)
        {
            return;
        }

        var list = panes.IsWide ? parts.Rows : parts.Stacked;
        var at = list.Items.ToList().FindIndex(i => i is ListRow { IsOn: true } || ReferenceEquals(i, picked));
        if (at >= 0 && list.ContainerFromIndex(at) is null)
        {
            // why: this asks the page around the list to scroll too, past a note the person has not closed; Bring decides that
            var page = list.FindAncestorOfType<PageScroll>();
            var offset = page?.Offset ?? default;
            list.ScrollIntoView(at);
            page?.Offset = offset;
        }
    }

    private static void Bring(Control view, Control place, bool closed)
    {
        var page = view.GetVisualDescendants().OfType<PageScroll>().FirstOrDefault();

        // why: a note the person has not closed comes before the card, unless they were past it. The list still goes to the card, for when
        // the note is closed, and the page then goes back to its start.
        var atNote = closed && AtNote(page);

        // why: the list stops the request once it has moved, so a page that scrolls around the list goes to it here
        // A real number, and only on a long page: an offset of infinity is kept, and applied when the page grows later.
        if (!atNote && page is not null && IsLong(page))
        {
            page.Offset = new Vector(0, page.Extent.Height - page.Viewport.Height);
        }

        place.BringIntoView();
        if (atNote)
        {
            page?.Offset = default;
        }
    }

    // whether the page stands at its start with a note up
    private static bool AtNote(PageScroll? page) => page is { Content: FirstThenRest { Leads: not null }, Offset.Y: <= 0.5 };

    private static bool IsLong(PageScroll page) => page.Extent.Height > page.Viewport.Height;

    // The card at the top of what a person scrolled to, or null while the picked one is still in view. A sliver too small to tap is not in view.
    private static string? InFront(Control view, ItemsControl stacked, ListDetail panes)
    {
        // why: under a note at the top of a long page only a strip of the list shows, and the phone scrolls it on its own after a fold
        if (view.GetVisualDescendants().OfType<PageScroll>().FirstOrDefault() is { } page && AtNote(page) && IsLong(page))
        {
            return null;
        }

        var cards = stacked.GetRealizedContainers()
            .Where(static c => c.IsEffectivelyVisible)
            .SelectMany<Control, (string Id, double Height)>(c => IdOf(c.DataContext) is { } id ? [(id, InView(c, view))] : [])
            .Where(static c => c.Height >= Tap).ToList();
        return cards.Count == 0 || cards.Exists(c => string.Equals(c.Id, panes.Picked?.Id, StringComparison.Ordinal)) ? null : cards[0].Id;
    }

    private static string? IdOf(object? drawn) => drawn switch
    {
        IListed item => item.Id,
        IListRow row => row.Id,
        _ => null,
    };

    private static bool IsTyping(Control view) =>
        TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement() is TextBox box && view.IsVisualAncestorOf(box);

    // why: what the list or the page cuts off is not in view, also where it would lie over a note above the list
    private static double InView(Control card, Control view)
    {
        var seen = Area(card, view).Intersect(new Rect(view.Bounds.Size));
        foreach (var above in card.GetVisualAncestors().OfType<Control>().TakeWhile(a => a != view).Where(static a => a.ClipToBounds))
        {
            seen = seen.Intersect(Area(above, view));
        }

        return seen.Height;
    }

    private static Rect Area(Control control, Control view) =>
        control.TranslatePoint(default, view) is { } at ? new Rect(at, control.Bounds.Size) : default;

    // Where the picked item is: its row beside it, or its card between the others.
    private static Control? Place(Control view, ListDetail panes)
    {
        var drawn = view.GetVisualDescendants().OfType<Control>();
        return panes.IsWide
            ? drawn.FirstOrDefault(static c => c is Button { DataContext: IListRow { IsOn: true } })
            : drawn.FirstOrDefault(c => panes.Picked is { } picked && ReferenceEquals(c.DataContext, picked));
    }
}
