namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A review thread under its line (#2980).</summary>
internal sealed class ReviewDiffThreadRow(ReviewThreadViewModel thread, bool isLast) : ReviewDiffRow(isLast)
{
    public override ReviewDiffRowKind Kind => ReviewDiffRowKind.Thread;

    public ReviewThreadViewModel Thread { get; } = thread;

    /// <inheritdoc />
    internal override object Content => Thread;
}
