using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The importance-ordered Review Guide shown at the top of the panel column (<see cref="ReviewPageViewModel"/>, continued).</summary>
internal sealed partial class ReviewPageViewModel
{
    /// <summary>True when the server sent a review guide.</summary>
    public bool HasGuide { get; private set => Set(ref field, value); }

    /// <summary>"Triaged by jev-1.16.0" or "Heuristic triage"; empty when no guide is present.</summary>
    public string GuideSourceText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The guide's importance sections, in priority order.</summary>
    public ObservableCollection<ReviewGuideSectionViewModel> GuideSections { get; } = [];

    /// <summary>Jumps to the named section in the diff (expanding it if folded).</summary>
    /// <param name="title">The section's title, matching the diff group header.</param>
    internal void JumpToGuideSection(string title)
    {
        if (Diff.Groups.FirstOrDefault(g => string.Equals(g.Name, title, StringComparison.Ordinal)) is { } group)
        {
            if (group.IsFolded)
            {
                group.IsFolded = false;
            }

            Focus = new ReviewFocus(ReviewFocusRegion.GroupHeader, group.Name);
        }
    }

    private void ShowGuide(ReviewGuideView? guide)
    {
        GuideSections.Clear();
        if (guide is null || guide.Sections.Count == 0)
        {
            HasGuide = false;
            GuideSourceText = string.Empty;
            return;
        }

        GuideSourceText = string.Equals(guide.Source, "jev", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(guide.Model)
            ? "Triaged by " + guide.Model
            : "Heuristic triage";
        foreach (var section in guide.Sections)
        {
            GuideSections.Add(new ReviewGuideSectionViewModel(section));
        }

        HasGuide = true;
    }

    private void ClearGuide()
    {
        GuideSections.Clear();
        HasGuide = false;
        GuideSourceText = string.Empty;
    }
}
