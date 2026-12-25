namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One part of the summary strip (review page spec §6.2, §16): its words, the panel it jumps to, and its screen-reader name.</summary>
internal sealed class ReviewStripSegmentViewModel(string panel, string text, StateGlyph glyph, bool isLoading, bool isMuted = false) : ObservableObject
{
    /// <summary>The panel the part jumps to; empty for a placeholder.</summary>
    public string Panel { get; } = panel;

    /// <summary>The part's words ("3 open", "Covers Ph5, REQ-E3", "Reading checks…").</summary>
    public string Text { get; } = text;

    /// <summary>The part's state glyph.</summary>
    public StateGlyph Glyph { get; } = glyph;

    /// <summary>True when the part says something is absent (no checks, no doc): grey, no pass glyph.</summary>
    public bool IsMuted { get; } = isMuted;

    /// <summary>True for a placeholder while the page loads.</summary>
    public bool IsLoading { get; } = isLoading;

    /// <summary>True when pressing the segment can jump to a visible card.</summary>
    public bool CanJump { get; internal init; } = !isLoading;

    /// <summary>True when the part draws its glyph: not while loading, and not for a muted part, whose glyph is none.</summary>
    public bool ShowsGlyph => !IsLoading && Glyph != StateGlyph.None;

    /// <summary>The screen-reader name: the panel's title and the words.</summary>
    public string AutomationName { get; } = isLoading ? text : ReviewPanelViewModel.TitleOf(panel) + ": " + text;
}
