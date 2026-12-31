namespace Aw.Sindri.Contracts.Reviews;

/// <summary>What a post did.</summary>
/// <param name="Already">True when the finding was on the pull request before.</param>
/// <param name="Unsure">True when the forge can't say whether the comment is there.</param>
public sealed record ReviewFindingPosted(bool Already, bool Unsure = false);
