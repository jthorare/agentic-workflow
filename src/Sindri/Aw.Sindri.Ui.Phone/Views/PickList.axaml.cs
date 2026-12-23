using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    /// <param name="stacked">What draws every item on the closed phone.</param>
    /// <param name="side">What scrolls the picked item.</param>
    /// <param name="shown">What draws the picked item.</param>
    /// <param name="panes">The tab's list, once the view has its model.</param>
    internal static void Follow(Control view, ItemsControl stacked, ScrollViewer side, ItemsControl shown, Func<ListDetail?> panes)
    {
        // why: noted while scrolling, because by the time the size change is told the cards are laid out for the new width, and other ones are in view
        string? inFront = null;
        view.SizeChanged += (_, e) =>
        {
            Fit(view, panes(), e.NewSize.Width, inFront);
            inFront = e.NewSize.Width < Wide ? inFront : null;
        };
        view.DataContextChanged += (_, _) => Fit(view, panes(), view.Bounds.Width, inFront);
        view.AddHandler(
            ScrollViewer.ScrollChangedEvent,
            (_, e) =>
            {
                if (e.OffsetDelta.Y != 0 && panes() is { IsWide: false } list && view.Bounds.Width < Wide)
                {
                    inFront = InFront(view, stacked, list);
                }
            },
            RoutingStrategies.Bubble);
        view.AddHandler(
            GotFocusEvent,
            (_, e) =>
            {
                if (e.Source is StyledElement { DataContext: IListed item })
                {
                    inFront = null;
                    panes()?.Pick(item.Id);
                }
            },
            RoutingStrategies.Bubble);
        OpenAtTop(side, shown);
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

    private static void Fit(Control view, ListDetail? panes, double width, string? inFront)
    {
        if (panes is null || width <= 0 || panes.IsWide == (width >= Wide))
        {
            return;
        }

        // Opened: a person who only scrolled goes on with the card they had in front of them. One who types stays with that card.
        if (!panes.IsWide && inFront is not null && !IsTyping(view))
        {
            panes.Pick(inFront);
        }

        panes.IsWide = width >= Wide;
        Dispatcher.UIThread.Post(() => Place(view, panes)?.BringIntoView(), DispatcherPriority.Background);
    }

    // The card at the top of what a person scrolled to, or null while the picked one is still in view. A sliver too small to tap is not in view.
    private static string? InFront(Control view, ItemsControl stacked, ListDetail panes)
    {
        var cards = stacked.GetRealizedContainers()
            .SelectMany<Control, (IListed Item, double Height)>(c => c.DataContext is IListed item ? [(item, InView(c, view))] : [])
            .Where(static c => c.Height >= Tap).ToList();
        return cards.Count == 0 || cards.Exists(c => ReferenceEquals(c.Item, panes.Picked)) ? null : cards[0].Item.Id;
    }

    private static bool IsTyping(Control view) =>
        TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement() is TextBox box && view.IsVisualAncestorOf(box);

    private static double InView(Control card, Control view)
    {
        var top = card.TranslatePoint(default, view)?.Y ?? view.Bounds.Height;
        return Math.Min(top + card.Bounds.Height, view.Bounds.Height) - Math.Max(top, 0);
    }

    // Where the picked item is: its row beside it, or its card between the others.
    private static Control? Place(Control view, ListDetail panes)
    {
        var drawn = view.GetVisualDescendants().OfType<Control>();
        return panes.IsWide
            ? drawn.FirstOrDefault(static c => c is Button { DataContext: ListRow { IsOn: true } })
            : drawn.FirstOrDefault(c => panes.Picked is { } picked && ReferenceEquals(c.DataContext, picked));
    }
}
