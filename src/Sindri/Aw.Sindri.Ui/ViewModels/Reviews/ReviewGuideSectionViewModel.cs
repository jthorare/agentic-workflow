using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One row in the Review Guide card.</summary>
internal sealed class ReviewGuideSectionViewModel
{
    /// <summary>Builds a guide section row from the served API view.</summary>
    /// <param name="served">The section from the server.</param>
    internal ReviewGuideSectionViewModel(ReviewGuideSectionView served)
    {
        Title = served.Title;
        Summary = served.Summary;
        IsMustReview = string.Equals(served.Key, "mustReview", StringComparison.Ordinal);
        AutomationName = $"{served.Title}: {served.Summary}";
    }

    /// <summary>The section title (also matches its diff group header).</summary>
    public string Title { get; }

    /// <summary>The deterministic file count, +/- and risk summary.</summary>
    public string Summary { get; }

    /// <summary>True when this section is the top-priority Must review bucket.</summary>
    public bool IsMustReview { get; }

    /// <summary>Accessible name for screen readers.</summary>
    public string AutomationName { get; }
}
