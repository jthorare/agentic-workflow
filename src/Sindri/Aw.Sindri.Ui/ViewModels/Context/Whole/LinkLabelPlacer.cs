namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// Where a link's label goes (#3678): whole on a free stretch between the two nodes, or not at all, never under a node or a heading. It sits on the middle of
/// the stretch when that is free, else it slides along the stretch to the nearest free place (#4581).
/// </summary>
internal static class LinkLabelPlacer
{
    /// <summary>The room a label keeps beyond its own size: 8 px on each side.</summary>
    internal const double Clearance = 16;

    /// <summary>Places a label; a slid one follows the line between the two nodes' centres.</summary>
    /// <param name="from">The link's first node.</param>
    /// <param name="to">The link's second node.</param>
    /// <param name="width">The label's width.</param>
    /// <param name="height">The label's height.</param>
    /// <param name="nodes">Every obstacle on the canvas: each node and each heading strip (#4442).</param>
    /// <returns>The label's rectangle: centred on the stretch, or slid along it off what lies on the centre; null when no place on a stretch is free.</returns>
    internal static WholeRect? Place(WholeRect from, WholeRect to, double width, double height, IReadOnlyList<WholeRect> nodes) =>
        Place(from, to, (width, height), nodes, (from.CenterX, from.CenterY, to.CenterX, to.CenterY));

    /// <summary>Places a label; a slid one follows the line the canvas draws for the link (#4581).</summary>
    /// <param name="from">The link's first node.</param>
    /// <param name="to">The link's second node.</param>
    /// <param name="label">The label's width and height.</param>
    /// <param name="nodes">Every obstacle on the canvas: each node and each heading strip (#4442).</param>
    /// <param name="drawn">The line the canvas draws for the link.</param>
    /// <returns>The label's rectangle: centred on the stretch, or slid along it off what lies on the centre; null when no place on a stretch is free.</returns>
    internal static WholeRect? Place(WholeRect from, WholeRect to, (double Width, double Height) label, IReadOnlyList<WholeRect> nodes, (double X1, double Y1, double X2, double Y2) drawn)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        // The stretch between two nodes side by side is the stretch between two nodes one above the other with x and y swapped.
        var (turnedFrom, turnedTo) = (Turned(from), Turned(to));
        (double Width, double Height) turnedLabel = (label.Height, label.Width);
        (double X1, double Y1, double X2, double Y2) turnedDrawn = (drawn.Y1, drawn.X1, drawn.Y2, drawn.X2);
        var centred = Centred(turnedFrom, turnedTo, turnedLabel).Select(Turned).Concat(Centred(from, to, label));
        var slid = Slid(turnedFrom, turnedTo, turnedLabel, nodes.Select(Turned), turnedDrawn).Select(Turned).Concat(Slid(from, to, label, nodes, drawn));
        return FirstFree(centred, nodes) ?? FirstFree(slid, nodes);   // both centres first: a label that had a place keeps it
    }

    private static WholeRect? FirstFree(IEnumerable<WholeRect> candidates, IReadOnlyList<WholeRect> obstacles)
    {
        foreach (var candidate in candidates)
        {
            if (!obstacles.Any(candidate.Intersects))
            {
                return candidate;
            }
        }

        return null;
    }

    private static WholeRect Turned(WholeRect rect) => new(rect.Y, rect.X, rect.Height, rect.Width);

    // The gap between two nodes, one above the other: where the label's top may be (8 px off each node) and where it is when the label is centred.
    // Null when the gap is not as tall as the label and its clearance.
    private static (double Low, double High, double Middle)? Gap(WholeRect a, WholeRect b, double height)
    {
        var (top, bottom) = a.Y <= b.Y ? (a, b) : (b, a);
        var rise = bottom.Y - top.Bottom;
        if (rise < height + Clearance)
        {
            return null;
        }

        var low = top.Bottom + (Clearance / 2);
        return (low, Math.Max(low, bottom.Y - (Clearance / 2) - height), top.Bottom + ((rise - height) / 2));
    }

    // The label on the middle of the gap, half way between the two nodes' centres.
    private static IEnumerable<WholeRect> Centred(WholeRect a, WholeRect b, (double Width, double Height) label)
    {
        if (Gap(a, b, label.Height) is { } gap)
        {
            yield return new WholeRect(((a.CenterX + b.CenterX) / 2) - (label.Width / 2), gap.Middle, label.Width, label.Height);
        }
    }

    // The label slid along the gap (#4581): 8 px above and 8 px below each obstacle that lies on the label's way (nearer when a node's own 8 px leave less),
    // nearest to the middle first, and on the line drawn for the link.
    private static IEnumerable<WholeRect> Slid(WholeRect a, WholeRect b, (double Width, double Height) label, IEnumerable<WholeRect> obstacles, (double X1, double Y1, double X2, double Y2) drawn)
    {
        if (Gap(a, b, label.Height) is not { } gap)
        {
            yield break;
        }

        // A drawn line that does not rise has no place for each height: the line between the centres does (a gap has the centres at different heights).
        var line = Math.Abs(drawn.Y2 - drawn.Y1) > 1e-9 ? drawn : (a.CenterX, a.CenterY, b.CenterX, b.CenterY);
        var (first, last) = (LeftAt(line, label, gap.Low), LeftAt(line, label, gap.High));
        var (left, right) = (Math.Min(first, last), Math.Max(first, last) + label.Width);
        var crossing = obstacles.Where(o => o.Bottom > gap.Low && o.Y < gap.High + label.Height && o.Right > left && o.X < right);
        var tops = crossing.SelectMany(o => (double[])[o.Y - label.Height - (Clearance / 2), o.Bottom + (Clearance / 2)]).Select(y => Math.Clamp(y, gap.Low, gap.High)).Distinct().OrderBy(y => Math.Abs(y - gap.Middle));
        foreach (var y in tops)
        {
            yield return new WholeRect(LeftAt(line, label, y), y, label.Width, label.Height);
        }
    }

    // The left edge of a label whose top is at y and whose centre lies on the line.
    private static double LeftAt((double X1, double Y1, double X2, double Y2) line, (double Width, double Height) label, double y)
    {
        var along = (y + (label.Height / 2) - line.Y1) / (line.Y2 - line.Y1);
        return line.X1 + ((line.X2 - line.X1) * along) - (label.Width / 2);
    }
}
