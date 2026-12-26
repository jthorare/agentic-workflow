namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A pull request whose head is in a checkout of the profile, ready to be read. The title, the text and the file names are untrusted.</summary>
/// <param name="Pull">The pull request's link.</param>
/// <param name="Repo">The profile's name of the checkout.</param>
/// <param name="Head">The head commit, now in the checkout.</param>
/// <param name="Base">The base branch.</param>
/// <param name="Title">The pull request's title, redacted.</param>
/// <param name="Text">The pull request's description, redacted and cut.</param>
/// <param name="Files">The files the head changes against the base.</param>
/// <param name="Unlisted">Changed files past the ones in <paramref name="Files"/>.</param>
public sealed record PullCheckout(string Pull, string Repo, string Head, string Base, string Title, string Text, IReadOnlyList<string> Files, int Unlisted);
