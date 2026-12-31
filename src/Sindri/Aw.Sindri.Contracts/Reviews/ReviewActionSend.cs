namespace Aw.Sindri.Contracts.Reviews;

/// <summary>POST /sindri/reviews/{owner}/{repo}/{number}/action (#5525 R3): a custom shell action of the review bar, and the PR's values Sindri puts into it. The UI substitutes nothing: Sindri quotes each value.</summary>
/// <param name="Command">The shell script with {url}, {number}, {repo}, {head} and {base} in it.</param>
/// <param name="Url">The PR's address.</param>
/// <param name="Head">The head branch.</param>
/// <param name="Base">The base branch.</param>
public sealed record ReviewActionSend(string Command, string Url, string Head, string Base);
