namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A finding under its line (issue 6742).</summary>
internal sealed class ReviewDiffFindingRow(ReviewFindingViewModel finding, bool isLast) : ReviewDiffRow(isLast)
{
    public override ReviewDiffRowKind Kind => ReviewDiffRowKind.Finding;

    /// <summary>The finding.</summary>
    public ReviewFindingViewModel Finding { get; } = finding;

    /// <inheritdoc />
    internal override object Content => Finding;
}
