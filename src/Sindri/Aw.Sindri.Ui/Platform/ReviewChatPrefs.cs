namespace Aw.Sindri.Ui.Platform;

/// <summary>The viewer's review chat pane and custom review buttons (#5525 R3): the pane's width and the buttons on the review bar.</summary>
/// <param name="Width">The chat pane's width in pixels.</param>
/// <param name="Actions">The custom buttons, in order. Null reads as none.</param>
internal sealed record ReviewChatPrefs(double Width = ReviewChatPrefs.DefaultWidth, IReadOnlyList<ReviewActionPref>? Actions = null)
{
    /// <summary>The width a first run shows; a double-click on the splitter returns to it.</summary>
    internal const double DefaultWidth = 380;

    /// <summary>The narrowest pane.</summary>
    internal const double MinWidth = 280;

    /// <summary>The widest pane.</summary>
    internal const double MaxWidth = 720;

    /// <summary>The most custom buttons kept.</summary>
    internal const int MaxActions = 12;

    /// <summary>The prefs with the width in range and only the valid buttons, the first <see cref="MaxActions"/>.</summary>
    /// <returns>The clamped prefs.</returns>
    internal ReviewChatPrefs Clamp() => new(
        double.IsFinite(Width) ? Math.Clamp(Width, MinWidth, MaxWidth) : DefaultWidth,
        [.. (Actions ?? []).Where(static a => a is { IsValid: true }).Take(MaxActions)]);

    /// <summary>True when both hold the same width and the same buttons; null is the defaults.</summary>
    /// <param name="a">One side.</param>
    /// <param name="b">The other.</param>
    /// <returns>True when they are the same.</returns>
    internal static bool Same(ReviewChatPrefs? a, ReviewChatPrefs? b)
    {
        var (x, y) = (a ?? new ReviewChatPrefs(), b ?? new ReviewChatPrefs());
        return x.Width.Equals(y.Width) && (x.Actions ?? []).SequenceEqual(y.Actions ?? []);
    }
}
