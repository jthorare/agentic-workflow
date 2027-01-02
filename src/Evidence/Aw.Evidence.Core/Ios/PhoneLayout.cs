using System.Globalization;
using Aw.Evidence.Core.Geometry;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Lint;

namespace Aw.Evidence.Core.Ios;

/// <summary>
/// The layout rules of a phone frame, from the app's element tree and the picture of the same moment: the pose's size, controls of 44 points, text of 4.5:1
/// contrast whose letters aren't cut, nothing outside the screen or under the clock, where the first card starts, the page lint (overlap, past the edge, placeholders), and
/// what a frame with the keyboard up or after a fold must show. No model takes part.
/// </summary>
public static class PhoneLayout
{
    /// <summary>The smallest side of a control, in points.</summary>
    public const double TouchTarget = 44;

    /// <summary>The smallest contrast of a text.</summary>
    public const double TextContrast = 4.5;

    private const double Slack = 0.5;   // half a point: layout rounds to whole pixels
    private const double NoInk = 1.05;
    private static readonly ElementStyle _noStyle = new(TextOverflow: null, Overflow: null, Color: null);

    /// <summary>Checks one frame.</summary>
    /// <param name="root">The app's element tree.</param>
    /// <param name="frame">The picture, at a whole number of pixels per point.</param>
    /// <param name="screen">The screen.</param>
    /// <param name="pose">The pose.</param>
    /// <returns>Every finding; <see cref="IsAdvice"/> tells the ones that don't fail the frame.</returns>
    public static IReadOnlyList<LintFinding> Check(PhoneNode root, RgbaImage frame, IosScreen screen, IosPose pose)
    {
        var size = IosPoses.SizeOf(pose);
        var scale = frame.Width / size.W;
        var appFits = Math.Abs(root.Width - size.W) <= Slack && Math.Abs(root.Height - size.H) <= Slack;
        if (!appFits || scale < 1 || frame.Width != size.W * scale || frame.Height != size.H * scale)
        {
            var app = Text($"the app is {root.Width:0.#}x{root.Height:0.#} points and the picture {frame.Width}x{frame.Height} pixels");
            return [new(LintRule.ScreenSize, root.Type, $"{app}; {IosPoses.NameOf(pose)} is {size.Describe()} points")];
        }

        var shown = PhoneShown.Of(root);
        List<LintFinding> findings =
        [
            .. Controls(shown, size),
            .. shown.Controls.Union(shown.Texts).SelectMany(n => Edges(n, size)),
            .. shown.Texts.SelectMany(t => TextFindings(t, frame, scale)),
            .. PhoneStates.Check(root, screen),
        ];
        if (screen.FirstCard is { } card && (card.Poses is null || card.Poses.Contains(pose)))
        {
            findings.AddRange(FirstCard(root, card));
        }

        return findings;
    }

    /// <summary>True for a finding that is worth a look and no failure: edges that are 1 to 4 points out of line are often meant.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>Whether it is advice.</returns>
    public static bool IsAdvice(LintFinding finding) => finding.Rule == LintRule.MisalignedEdge;

    private static List<LintFinding> Controls(PhoneShown shown, ViewportSize size)
    {
        var controls = shown.Controls;
        List<LintFinding> findings = [.. PageLint.Check(new PageSnapshot([.. controls.Select(Element)], size))];
        foreach (var (node, _, _, _, _) in controls.Where(static c => !c.IsCut && (c.Node.Width < TouchTarget - Slack || c.Node.Height < TouchTarget - Slack)))
        {
            var found = Text($"{node.Width:0.#}x{node.Height:0.#} points; a finger needs {TouchTarget}x{TouchTarget}");
            findings.Add(new(LintRule.TouchTarget, Label(node), found));
        }

        foreach (var text in shown.Texts.Where(static t => !t.InControl))
        {
            findings.AddRange(controls.Where(c => !ReferenceEquals(c.Node, text.Node) && Inset(c.Seen).Overlaps(Inset(text.Seen)))
                .Select(c => new LintFinding(LintRule.Overlap, $"{Label(text.Node)} / {Label(c.Node)}", "a control lies over a text beside it")));
        }

        var texts = PageLint.Check(new PageSnapshot([.. shown.Texts.Select(Element)], size));
        findings.AddRange(texts.Where(static f => f.Rule is LintRule.PhoneOverflow or LintRule.UnresolvedPlaceholder));
        return findings;
    }

    private static IEnumerable<LintFinding> Edges(PhoneShownNode shown, ViewportSize size)
    {
        var (node, seen) = (shown.Node, shown.Seen);
        if (!shown.InList && (node.X < -Slack || node.Y < -Slack || node.Y + node.Height > size.H + Slack))
        {
            yield return new(LintRule.CutByScreen, Label(node), Text($"at {node.X:0.#}, {node.Y:0.#} with {node.Width:0.#}x{node.Height:0.#} points"));
        }

        var free = size.W - IosPoses.StatusColumn;
        if (seen.Right > free + Slack && seen.Right <= size.W)   // what passes the screen's edge too is found as that
        {
            yield return new(LintRule.StatusColumn, Label(node), Text($"reaches {seen.Right:0.#}; the time and the battery start at {free:0.#}"));
        }

        if (node.Text?.Contains("coming soon", StringComparison.OrdinalIgnoreCase) == true)
        {
            yield return new(LintRule.UnresolvedPlaceholder, Label(node), "this part of the app isn't made yet");
        }
    }

    private static IEnumerable<LintFinding> TextFindings(PhoneShownNode text, RgbaImage frame, int scale)
    {
        if (PixelsOf(text.Seen, frame, scale) is not { } area)
        {
            yield break;
        }

        var ink = TextInk.Read(frame, area);
        if (ink.Contrast <= NoInk)
        {
            yield break;   // one flat colour: something opaque is drawn over it
        }

        if (text.Node.Enabled && !text.InFade && text.Seen.H > text.Node.Height / 2 && ink.Contrast < TextContrast)
        {
            yield return new(LintRule.LowContrast, Label(text.Node), Text($"{ink.Contrast:0.0}:1; text needs {TextContrast}:1"));
        }

        if (ink.TouchesBottom && !text.IsCut)
        {
            yield return new(LintRule.SlicedText, Label(text.Node), Text($"the letters reach the last row of the text's {text.Node.Height:0.#} points"));
        }
    }

    private static IEnumerable<LintFinding> FirstCard(PhoneNode root, IosFirstCard rule)
    {
        var list = PhoneShown.All(root).FirstOrDefault(n => n.Visible && string.Equals(n.Name, rule.Within, StringComparison.Ordinal));
        var first = list is null ? null : PhoneShown.All(list).FirstOrDefault(static n => n is { Visible: true, IsTappable: true });
        if (first is null)
        {
            yield return new(LintRule.FirstCard, rule.Within, "no card shows in this list");
        }
        else if (first.Y > rule.MaxTop + Slack)
        {
            yield return new(LintRule.FirstCard, Label(first), Text($"starts {first.Y:0.#} points down; the limit is {rule.MaxTop:0.#}"));
        }
    }

    private static Region? PixelsOf(Box box, RgbaImage frame, int scale)
    {
        var x = Math.Max(0, (int)Math.Floor(box.X * scale));
        var y = Math.Max(0, (int)Math.Floor(box.Y * scale));
        // outward: a box that ends between two rows of pixels owns the lower one too, and a 'j' that just fits would else read as cut
        var region = new Region(x, y, Math.Min(frame.Width, Out(box.Right * scale)) - x, Math.Min(frame.Height, Out((box.Y + box.H) * scale)) - y);
        return region.FitsIn(frame.Width, frame.Height) ? region : null;
    }

    // Two rows that touch share an edge that layout rounds, so they'd else overlap by a hair.
    private static Box Inset(Box box) => new(box.X + Slack, box.Y + Slack, Math.Max(0, box.W - (2 * Slack)), Math.Max(0, box.H - (2 * Slack)));

    private static int Out(double edge) => (int)Math.Ceiling(edge - 0.01);

    // The driver tells no style, and a phone has no hover: the rules that read them find nothing.
    private static PageElement Element(PhoneShownNode shown) =>
        new(Label(shown.Node), Inset(shown.Seen), shown.Node.Text ?? string.Empty, _noStyle, HasHoverState: true, HasFocusState: true);

    private static string Label(PhoneNode node)
    {
        const int Longest = 60;
        var words = node.Name ?? node.Text ?? PhoneShown.All(node).Select(static n => n.Text).FirstOrDefault(static t => t is not null) ?? "without words";
        return $"{node.Type} \"{(words.Length <= Longest ? words : words[..Longest] + "…")}\"";
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
