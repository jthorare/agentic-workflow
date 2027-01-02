using Aw.Evidence.Core.Geometry;

namespace Aw.Evidence.Core.Ios;

/// <summary>The controls and texts of a tree that are on the screen: shown, and not scrolled out of view.</summary>
/// <param name="Controls">The controls a person taps, outermost only.</param>
/// <param name="Texts">The texts.</param>
internal sealed record PhoneShown(IReadOnlyList<PhoneShownNode> Controls, IReadOnlyList<PhoneShownNode> Texts)
{
    private const double Slack = 0.5;
    private const double Fade = 32;   // the height of Border.list-fade in the app's PhoneStyles.axaml
    private const string Sheet = "ModalSheetHost";   // the app's sheet: opaque, and over everything drawn before it

    internal static PhoneShown Of(PhoneNode root)
    {
        List<PhoneShownNode> controls = [];
        List<PhoneShownNode> texts = [];
        const double Wide = 1e6;   // only the height of the screen cuts: what passes its right edge has to be found, not hidden
        Walk(root, new Box(root.X - Wide, root.Y, 2 * Wide, root.Height), new Place(InControl: false, InList: false), controls, texts);
        return new PhoneShown(controls, texts);
    }

    /// <summary>The element and everything in it, in drawing order.</summary>
    internal static IEnumerable<PhoneNode> All(PhoneNode node) => node.Children.SelectMany(All).Prepend(node);

    private static void Walk(PhoneNode node, Box window, Place place, List<PhoneShownNode> controls, List<PhoneShownNode> texts)
    {
        if (!node.Visible || Is(node, "ScrollBar"))   // its arrows are for a mouse
        {
            return;
        }

        if (Is(node, Sheet))
        {
            Cover(node.Box, controls, texts);
        }

        var seen = Common(node.Box, window);
        if (seen is not null)
        {
            Keep(Seen(node, seen, window, place), controls, texts);
        }

        var scrolls = Is(node, "ScrollContentPresenter");
        var inner = Clips(node) ? seen ?? new Box(0, 0, 0, 0) : window;
        var within = new Place(place.InControl || node.IsTappable, place.InList || scrolls);
        foreach (var child in node.Children)
        {
            Walk(child, inner, within, controls, texts);
        }
    }

    private static void Cover(Box sheet, List<PhoneShownNode> controls, List<PhoneShownNode> texts)
    {
        _ = controls.RemoveAll(c => Common(c.Seen, sheet) is not null);
        _ = texts.RemoveAll(t => Common(t.Seen, sheet) is not null);
    }

    private static PhoneShownNode Seen(PhoneNode node, Box seen, Box window, Place place) =>
        new(node, seen, place.InControl, place.InList, seen.W < node.Width - Slack || seen.H < node.Height - Slack)
        {
            InFade = place.InList && seen.Y + seen.H > window.Y + window.H - Fade,
        };

    private static void Keep(PhoneShownNode shown, List<PhoneShownNode> controls, List<PhoneShownNode> texts)
    {
        if (shown.Node.IsTappable && !shown.InControl)
        {
            controls.Add(shown);
        }

        // a control that repeats its label has the text in a child, and that child is the one drawn
        if (shown.Node.Children.Count == 0 && !string.IsNullOrWhiteSpace(shown.Node.Text))
        {
            texts.Add(shown);
        }
    }

    // a scrolling part, and the row that puts a state's word past its own end, for a screen reader alone
    private static bool Clips(PhoneNode node) => Is(node, "ScrollContentPresenter") || Is(node, "DotNameState");

    private static bool Is(PhoneNode node, string type) => string.Equals(node.Type, type, StringComparison.Ordinal);

    private static Box? Common(Box a, Box b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var width = Math.Min(a.X + a.W, b.X + b.W) - x;
        var height = Math.Min(a.Y + a.H, b.Y + b.H) - y;
        return width > 0 && height > 0 ? new Box(x, y, width, height) : null;
    }

    private readonly record struct Place(bool InControl, bool InList);
}
