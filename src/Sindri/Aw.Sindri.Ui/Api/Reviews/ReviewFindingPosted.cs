namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>What a post did.</summary>
/// <param name="Already">True when the finding was on the pull request before.</param>
internal sealed record ReviewFindingPosted(bool Already);
