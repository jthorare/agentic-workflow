namespace Aw.Sindri.Contracts.Reviews;

/// <summary>A group of files (§7.1 groups[]): its name and whether it starts folded.</summary>
public sealed record ReviewDiffGroupView(string Name, bool Folded, IReadOnlyList<ReviewDiffFileView> Files);
