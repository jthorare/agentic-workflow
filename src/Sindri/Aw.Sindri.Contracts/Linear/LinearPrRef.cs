namespace Aw.Sindri.Contracts.Linear;

/// <summary>The pull request linked to an issue.</summary>
/// <param name="Number">The PR number.</param>
/// <param name="Url">The PR's page.</param>
/// <param name="Review">The review state, in the Reviews badge's words.</param>
public sealed record LinearPrRef(int Number, string Url, string Review);
