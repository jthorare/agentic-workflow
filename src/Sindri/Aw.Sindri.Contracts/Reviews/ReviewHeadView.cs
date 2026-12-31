namespace Aw.Sindri.Contracts.Reviews;

/// <summary>A PR's head: the commit and its branch.</summary>
public sealed record ReviewHeadView(string Sha, string Sha7, string Branch);
