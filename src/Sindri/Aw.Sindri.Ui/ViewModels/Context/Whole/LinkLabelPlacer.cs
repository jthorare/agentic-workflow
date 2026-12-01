namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// Where a link's label goes (#3678): whole on a free stretch between the two nodes, or not at all, never under a node or a heading. It sits on the middle of
/// the stretch when that is free, else it slides along the stretch (#4581) to the middle of a free part of it, the nearest first, so it has the same air on
/// both sides (#4677). A link whose drawn line passes through a third node has no slid place: its label is left out (#4677).
/// </summary>
internal static class LinkLabelPlacer
{
    /// <summary>The room a label keeps beyond its own size: 8 px on each side.</summary>
    internal const double Clearance = 16;

    /// <summary>Places a label; a slid one follows the line between the two nodes' centres. No obstacle counts as a third node here.</summary>
    /// <param name="from">The link's first node.</param>
    /// <param name="to">The link's second node.</param>
    /// <param name="width">The label's width.</param>
    /// <param name="height">The label's height.</param>
    /// <param name="nodes">Every obstacle on the canvas: each node and each heading strip (#4442).</param>
    /// <returns>The label's rectangle: centred on the stretch, or slid along it off what lies on the centre; null when no place on a stretch is free.</returns>
    internal static WholeRect? Place(WholeRect from, WholeRect to, double width, double height, IReadOnlyList<WholeRect> nodes) =>
        Place(from, to, (width, height), (nodes, []), (from.CenterX, from.CenterY, to.CenterX, to.CenterY));

    /// <summary>Places a label; a slid one follows the line the canvas draws for the link (#4581).</summary>
    /// <param name="from">The link's first node.</param>
    /// <param name="to">The link's second node.</param>
    /// <param name="label">The label's width and height.</param>
    /// <param name="ground">Every obstacle on the canvas, each node and each heading strip (#4442), and the nodes alone: a label slides off any obstacle, but never beside a node its line passes through (#4677).</param>
    /// <param name="drawn">The line the canvas draws for the link.</param>
    /// <returns>The label's rectangle: centred on the stretch, or slid to the middle of a free part of it; null when no place on a stretch is free, or when the centre is taken and the line passes through a third node.</returns>
    internal static WholeRect? Place(WholeRect from, WholeRect to, (double Width, double Height) label, (IReadOnlyList<WholeRect> Obstacles, IReadOnlyList<WholeRect> Nodes) ground, (double X1, double Y1, double X2, double Y2) drawn)
    {
        var (obstacles, nodes) = ground;
        ArgumentNullException.ThrowIfNull(obstacles);
        ArgumentNullException.ThrowIfNull(nodes);

        // The stretch between two nodes side by side is the stretch between two nodes one above the other with x and y swapped.
        var (turnedFrom, turnedTo) = (Turned(from), Turned(to));
        (double Width, double Height) turnedLabel = (label.Height, label.Width);
        (double X1, double Y1, double X2, double Y2) turnedDrawn = (drawn.Y1, drawn.X1, drawn.Y2, drawn.X2);
        var centred = Centred(turnedFrom, turnedTo, turnedLabel, turnedDrawn).Select(Turned).Concat(Centred(from, to, label, drawn));
        if (FirstFree(centred, obstacles) is { } middle)
        {
            return middle;   // both centres first: a label that had a place keeps it
        }

        // A label beside a node the line runs behind reads as that node's label (#4677): such a link has no slid place.
        if (nodes.Any(n => n != from && n != to && PassesThrough(drawn, n)))
        {
            return null;
        }

        var slid = Slid(turnedFrom, turnedTo, turnedLabel, obstacles.Select(Turned), turnedDrawn).Select(Turned).Concat(Slid(from, to, label, obstacles, drawn));
        return FirstFree(slid, obstacles);
    }

    /// <summary>
    /// The free parts of a gap for the label's top (#4677): the gap without each blocked range. Every slid place is the middle of one, so no place is picked
    /// by its distance to an obstacle. A part has no length where a node's own 8 px leave no more room, or where two blocked ranges touch: it is one place.
    /// </summary>
    /// <param name="gap">Where the label's top may be: 8 px off each of the two nodes.</param>
    /// <param name="blocked">The ranges of the label's top that an obstacle takes, its 8 px on each side too.</param>
    /// <returns>The free parts, from the gap's low end to its high end.</returns>
    internal static IEnumerable<(double Low, double High)> FreeParts((double Low, double High) gap, IEnumerable<(double Low, double High)> blocked)
    {
        ArgumentNullException.ThrowIfNull(blocked);
        return FreePartsOf(gap, blocked);
    }

    private static IEnumerable<(double Low, double High)> FreePartsOf((double Low, double High) gap, IEnumerable<(double Low, double High)> blocked)
    {
        var start = gap.Low;
        foreach (var (low, high) in blocked.Where(r => r.Low < r.High && r.Low < gap.High && r.High > gap.Low).OrderBy(r => r.Low))
        {
            var end = Math.Max(low, gap.Low);
            if (end >= start)
            {
                yield return (start, end);
            }

            start = Math.Max(start, Math.Min(high, gap.High));
        }

        yield return (start, gap.High);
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

    // The label on the middle of the gap, half way up between the two nodes. Its centre is on the line the canvas draws when that line rises (#4677): an opened
    // area draws a link from side to side, so the midpoint of the two centres is off it by a quarter of the difference of the widths. Else it is the midpoint.
    private static IEnumerable<WholeRect> Centred(WholeRect a, WholeRect b, (double Width, double Height) label, (double X1, double Y1, double X2, double Y2) drawn)
    {
        if (Gap(a, b, label.Height) is not { } gap)
        {
            yield break;
        }

        var left = Math.Abs(drawn.Y2 - drawn.Y1) > 1e-9 ? LeftAt(drawn, label, gap.Middle) : ((a.CenterX + b.CenterX) / 2) - (label.Width / 2);
        yield return new WholeRect(left, gap.Middle, label.Width, label.Height);
    }

    // The label slid along the gap (#4581): on the middle of each free part of the gap (#4677), nearest to the gap's middle first, and on the line drawn for
    // the link. A part without length is one place: there a node's own 8 px leave the label less than 8 px to the obstacle.
    private static IEnumerable<WholeRect> Slid(WholeRect a, WholeRect b, (double Width, double Height) label, IEnumerable<WholeRect> obstacles, (double X1, double Y1, double X2, double Y2) drawn)
    {
        if (Gap(a, b, label.Height) is not { } gap)
        {
            yield break;
        }

        // A drawn line that does not rise has no place for each height: the line between the centres does (a gap has the centres at different heights).
        var line = Math.Abs(drawn.Y2 - drawn.Y1) > 1e-9 ? drawn : (a.CenterX, a.CenterY, b.CenterX, b.CenterY);
        var parts = FreeParts((gap.Low, gap.High), obstacles.Select(o => Blocked(o, label, line)));
        foreach (var y in parts.Select(p => (p.Low + p.High) / 2).Distinct().OrderBy(top => Math.Abs(top - gap.Middle)))
        {
            yield return new WholeRect(LeftAt(line, label, y), y, label.Width, label.Height);
        }
    }

    // The range of the label's top that an obstacle takes while the label follows the line: where the label is less than 8 px over or under the obstacle
    // and beside none of its sides. Empty (low is not under high) when the label passes the obstacle by.
    private static (double Low, double High) Blocked(WholeRect obstacle, (double Width, double Height) label, (double X1, double Y1, double X2, double Y2) line)
    {
        var (low, high) = (obstacle.Y - label.Height - (Clearance / 2), obstacle.Bottom + (Clearance / 2));
        if (Math.Abs(line.X2 - line.X1) < 1e-9)
        {
            // A line straight down: the label is over the obstacle at every height or at none.
            var left = LeftAt(line, label, low);
            return left < obstacle.Right && left + label.Width > obstacle.X ? (low, high) : (low, low);
        }

        var (first, last) = (TopAt(line, label, obstacle.X - label.Width), TopAt(line, label, obstacle.Right));
        return (Math.Max(low, Math.Min(first, last)), Math.Min(high, Math.Max(first, last)));
    }

    // Whether a line passes through a rectangle: a part of it with a length lies inside, so a line that only touches a side or a corner does not.
    private static bool PassesThrough((double X1, double Y1, double X2, double Y2) line, WholeRect rect)
    {
        var (enterX, leaveX) = Inside(line.X1, line.X2 - line.X1, (rect.X, rect.Right));
        var (enterY, leaveY) = Inside(line.Y1, line.Y2 - line.Y1, (rect.Y, rect.Bottom));
        return Math.Max(Math.Max(enterX, enterY), 0) < Math.Min(Math.Min(leaveX, leaveY), 1);
    }

    // The part of a line, 0 at its start and 1 at its end, that lies between two bounds on one axis. A line that does not move on this axis is between them
    // on all its length or on none of it (enter after leave).
    private static (double Enter, double Leave) Inside(double start, double delta, (double Low, double High) bounds)
    {
        if (Math.Abs(delta) < 1e-9)
        {
            return start > bounds.Low && start < bounds.High ? (double.NegativeInfinity, double.PositiveInfinity) : (double.PositiveInfinity, double.NegativeInfinity);
        }

        var (one, other) = ((bounds.Low - start) / delta, (bounds.High - start) / delta);
        return (Math.Min(one, other), Math.Max(one, other));
    }

    // The left edge of a label whose top is at y and whose centre lies on the line.
    private static double LeftAt((double X1, double Y1, double X2, double Y2) line, (double Width, double Height) label, double y)
    {
        var along = (y + (label.Height / 2) - line.Y1) / (line.Y2 - line.Y1);
        return line.X1 + ((line.X2 - line.X1) * along) - (label.Width / 2);
    }

    // The top of a label whose left edge is at a given x and whose centre lies on the line; the line is not straight down.
    private static double TopAt((double X1, double Y1, double X2, double Y2) line, (double Width, double Height) label, double left)
    {
        var along = (left + (label.Width / 2) - line.X1) / (line.X2 - line.X1);
        return line.Y1 + ((line.Y2 - line.Y1) * along) - (label.Height / 2);
    }
}
