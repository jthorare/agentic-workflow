namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A pull request whose head is in a checkout of the profile, ready to be read.</summary>
/// <param name="Pull">The pull request's link.</param>
/// <param name="Repo">The profile's name of the checkout.</param>
/// <param name="Head">The head commit, now in the checkout.</param>
/// <param name="Base">The base branch.</param>
public sealed record PullCheckout(string Pull, string Repo, string Head, string Base);
