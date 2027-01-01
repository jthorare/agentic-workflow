using Aw.Evidence.Core.Geometry;

namespace Aw.Evidence.Core.Ios;

/// <summary>The controls and texts of a tree that are on the screen: shown, and not scrolled out of view.</summary>
/// <param name="Controls">The controls a person taps, outermost only.</param>
/// <param name="Texts">The texts.</param>
internal sealed record PhoneShown(IReadOnlyList<PhoneShownNode> Controls, IReadOnlyList<PhoneShownNode> Texts)
{
    private const double Slack = 0.5;

    internal static PhoneShown Of(PhoneNode root)
    {
        List<PhoneShownNode> controls = [];
        List<PhoneShownNode> texts = [];
        const double Wide = 1e6;   // only the height of the screen cuts: what passes its right edge has to be found, not hidden
        Walk(root, new Box(root.X - Wide, root.Y, 2 * Wide, root.Height), inControl: false, controls, texts);
        return new PhoneShown(controls, texts);
    }

    /// <summary>The element and everything in it, in drawing order.</summary>
    internal static IEnumerable<PhoneNode> All(PhoneNode node) => node.Children.SelectMany(All).Prepend(node);

    private static void Walk(PhoneNode node, Box window, bool inControl, List<PhoneShownNode> controls, List<PhoneShownNode> texts)
    {
        if (!node.Visible || Is(node, "ScrollBar"))   // its arrows are for a mouse
        {
            return;
        }

        var seen = Common(node.Box, window);
        if (seen is not null)
        {
            Keep(new PhoneShownNode(node, seen, seen.W < node.Width - Slack || seen.H < node.Height - Slack), inControl, controls, texts);
        }

        // only a scrolling part hides what is outside it
        var inner = Is(node, "ScrollContentPresenter") ? seen ?? new Box(0, 0, 0, 0) : window;
        foreach (var child in node.Children)
        {
            Walk(child, inner, inControl || node.IsTappable, controls, texts);
        }
    }

    private static void Keep(PhoneShownNode shown, bool inControl, List<PhoneShownNode> controls, List<PhoneShownNode> texts)
    {
        if (shown.Node.IsTappable && !inControl)
        {
            controls.Add(shown);
        }

        // a control that repeats its label has the text in a child, and that child is the one drawn
        if (shown.Node.Children.Count == 0 && !string.IsNullOrWhiteSpace(shown.Node.Text))
        {
            texts.Add(shown);
        }
    }

    private static bool Is(PhoneNode node, string type) => string.Equals(node.Type, type, StringComparison.Ordinal);

    private static Box? Common(Box a, Box b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var width = Math.Min(a.X + a.W, b.X + b.W) - x;
        var height = Math.Min(a.Y + a.H, b.Y + b.H) - y;
        return width > 0 && height > 0 ? new Box(x, y, width, height) : null;
    }
}
