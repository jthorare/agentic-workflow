using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RunReviewAction;

/// <summary>Run a custom shell action of the review bar on one PR (POST /sindri/reviews/{owner}/{repo}/{number}/action; #5525 R3). A person or an agent session: the command is a shell script.</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Command">The script, 1 to 2,000 characters, with {url}, {number}, {repo}, {head} and {base} in it.</param>
/// <param name="Url">The PR's address.</param>
/// <param name="Head">The head branch.</param>
/// <param name="Base">The base branch.</param>
public sealed record RunReviewActionRequest(string Owner, string Repo, int Number, string Command, string Url, string Head, string Base) : ICommand<RunReviewActionResponse>;
