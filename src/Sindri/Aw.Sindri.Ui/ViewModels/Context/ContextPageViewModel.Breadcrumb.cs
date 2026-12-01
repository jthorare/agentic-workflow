namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The concept breadcrumb (<see cref="ContextPageViewModel"/>, continued): the concepts a question's anchors went through (#2974).</summary>
internal sealed partial class ContextPageViewModel
{
    /// <summary>The concepts the question's anchors landed in, in the order the anchors came; empty when no question was searched or none landed.</summary>
    public IReadOnlyList<ConceptCrumb> Breadcrumb { get; private set; } = [];

    /// <summary>Whether the breadcrumb line shows.</summary>
    public bool HasBreadcrumb => Breadcrumb.Count > 0;

    /// <summary>The breadcrumb as one line: the names joined by " &gt; ".</summary>
    public string BreadcrumbText => string.Empty;

    /// <summary>Opens a concept from the breadcrumb.</summary>
    /// <param name="id">The concept's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the scoped map is drawn.</returns>
    internal Task OpenCrumb(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
