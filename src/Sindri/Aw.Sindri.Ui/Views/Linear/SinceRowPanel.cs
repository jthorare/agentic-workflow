using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Linear;

#pragma warning disable MA0182 // why: LinearWorkView.axaml places it, which the analyzer cannot see
/// <summary>
/// The layout of one since-you-looked row (#5228). It takes three children in order: the key, the title and the facts (what changed, when, the chips).
/// With room for a title of <see cref="TitleMinWidth"/> beside the facts, the row is one line: key, title, facts, packed from the left, the title no wider than
/// <see cref="TitleMaxWidth"/> so the facts stay near it on a wide window. Without that room the facts go under the title, on a second line that starts where
/// the title starts. The key and the facts have fixed widths per group, so every row of a group makes the same choice and the columns line up; a row measures
/// only its own three children, never the list.
/// </summary>
internal sealed class SinceRowPanel : Panel
{
    /// <summary>The narrowest title the one-line layout accepts.</summary>
    public static readonly StyledProperty<double> TitleMinWidthProperty = AvaloniaProperty.Register<SinceRowPanel, double>(nameof(TitleMinWidth));

    /// <summary>The widest title column of the one-line layout.</summary>
    public static readonly StyledProperty<double> TitleMaxWidthProperty = AvaloniaProperty.Register<SinceRowPanel, double>(nameof(TitleMaxWidth), double.PositiveInfinity);

    /// <summary>The gap between the two lines of the wrapped layout.</summary>
    public static readonly StyledProperty<double> LineSpacingProperty = AvaloniaProperty.Register<SinceRowPanel, double>(nameof(LineSpacing));

    private double _factsWidth;   // the facts' width on one line, from the last measure

    static SinceRowPanel()
    {
        AffectsMeasure<SinceRowPanel>(TitleMinWidthProperty, TitleMaxWidthProperty, LineSpacingProperty);
    }

    /// <summary>The narrowest title the one-line layout accepts.</summary>
    public double TitleMinWidth
    {
        get => GetValue(TitleMinWidthProperty);
        set => SetValue(TitleMinWidthProperty, value);
    }

    /// <summary>The widest title column of the one-line layout.</summary>
    public double TitleMaxWidth
    {
        get => GetValue(TitleMaxWidthProperty);
        set => SetValue(TitleMaxWidthProperty, value);
    }

    /// <summary>The gap between the two lines of the wrapped layout.</summary>
    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    /// <summary>True when the last layout put the facts under the title.</summary>
    internal bool IsWrapped { get; private set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 3)
        {
            return base.MeasureOverride(availableSize);
        }

        var (key, title, facts) = (Children[0], Children[1], Children[2]);
        var unbound = new Size(double.PositiveInfinity, availableSize.Height);
        key.Measure(unbound);
        facts.Measure(unbound);
        _factsWidth = facts.DesiredSize.Width;
        var room = availableSize.Width - key.DesiredSize.Width - _factsWidth;
        IsWrapped = room < TitleMinWidth;
        if (!IsWrapped)
        {
            var column = Math.Min(room, TitleMaxWidth);
            title.Measure(new Size(column, availableSize.Height));
            // An unbounded width (no cap either) leaves the title its own width.
            var titleWidth = double.IsInfinity(column) ? title.DesiredSize.Width : column;
            return new Size(key.DesiredSize.Width + titleWidth + _factsWidth, Math.Max(key.DesiredSize.Height, Math.Max(title.DesiredSize.Height, facts.DesiredSize.Height)));
        }

        var under = Math.Max(0, availableSize.Width - key.DesiredSize.Width);
        title.Measure(new Size(under, availableSize.Height));
        facts.Measure(new Size(under, availableSize.Height));   // a wrapping child breaks its own line when even that is too narrow
        var first = Math.Max(key.DesiredSize.Height, title.DesiredSize.Height);
        var second = facts.DesiredSize.Height > 0 ? LineSpacing + facts.DesiredSize.Height : 0;
        return new Size(availableSize.Width, first + second);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 3)
        {
            return base.ArrangeOverride(finalSize);
        }

        var (key, title, facts) = (Children[0], Children[1], Children[2]);
        var keyWidth = key.DesiredSize.Width;
        if (!IsWrapped)
        {
            var column = Math.Max(0, Math.Min(finalSize.Width - keyWidth - _factsWidth, TitleMaxWidth));
            key.Arrange(new Rect(0, 0, keyWidth, finalSize.Height));
            title.Arrange(new Rect(keyWidth, 0, column, finalSize.Height));
            facts.Arrange(new Rect(keyWidth + column, 0, _factsWidth, finalSize.Height));
            return finalSize;
        }

        var under = Math.Max(0, finalSize.Width - keyWidth);
        var first = Math.Max(key.DesiredSize.Height, title.DesiredSize.Height);
        key.Arrange(new Rect(0, 0, keyWidth, first));
        title.Arrange(new Rect(keyWidth, 0, under, first));
        facts.Arrange(new Rect(keyWidth, first + LineSpacing, under, facts.DesiredSize.Height));
        return finalSize;
    }
}
#pragma warning restore MA0182
