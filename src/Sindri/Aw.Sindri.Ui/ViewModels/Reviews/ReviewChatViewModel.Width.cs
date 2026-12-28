using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The chat pane's width (<see cref="ReviewChatViewModel"/>, continued; #5525 R3): dragged by the splitter, kept with the other UI preferences, reset by a double-click.</summary>
internal sealed partial class ReviewChatViewModel
{
    private bool _widthLoaded;

    /// <summary>The pane's width in pixels, between <see cref="ReviewChatPrefs.MinWidth"/> and <see cref="ReviewChatPrefs.MaxWidth"/>.</summary>
    public double Width { get; private set => Set(ref field, value); } = ReviewChatPrefs.DefaultWidth;

    /// <summary>Reads the saved width once; a file that can't be read leaves the default.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the width is shown.</returns>
    internal async Task LoadWidth(CancellationToken cancellationToken)
    {
        if (_widthLoaded || _preferences is null)
        {
            return;
        }

        _widthLoaded = true;
        try
        {
            Width = (await _preferences.Load(cancellationToken).ConfigureAwait(true)).ReviewsChat?.Width ?? ReviewChatPrefs.DefaultWidth;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // why: the width is a convenience; the default stays
        }
    }

    /// <summary>The splitter moved: the pane takes the width at once, kept in range. Nothing is saved until <see cref="CommitWidth"/>.</summary>
    /// <param name="width">The width the drag asks for.</param>
    internal void DragWidth(double width) => Width = Math.Clamp(double.IsFinite(width) ? width : ReviewChatPrefs.DefaultWidth, ReviewChatPrefs.MinWidth, ReviewChatPrefs.MaxWidth);

    /// <summary>The drag ended: the width is kept for the next run.</summary>
    internal void CommitWidth()
    {
        var width = Width;
        _ = _preferences?.Update(p => p with { ReviewsChat = (p.ReviewsChat ?? new ReviewChatPrefs()) with { Width = width } });
    }

    /// <summary>A double-click on the splitter: the default width, kept.</summary>
    internal void ResetWidth()
    {
        Width = ReviewChatPrefs.DefaultWidth;
        CommitWidth();
    }
}
