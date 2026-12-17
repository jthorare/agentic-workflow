namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// One finding the reviewer raised, as the reviewer stated it at receipt time (issue 5222, position 03b). Learning (09) groups repeats by
/// <paramref name="Target"/> and <paramref name="Title"/>; a later disposition takes both from here, never from the author.
/// </summary>
/// <param name="FindingId">The review's finding id (finding-id.sh: &lt;file-slug&gt;-&lt;problem-slug&gt;).</param>
/// <param name="LineageKey">The key that links the same finding across re-reviews.</param>
/// <param name="Target">The skill or lens file that raised it (what a learned change would edit), not the reviewed code file.</param>
/// <param name="Title">A short, general problem statement with no paths, code or names.</param>
public sealed record ReceiptFinding(ReviewFindingId FindingId, string LineageKey, string Target, string Title);
