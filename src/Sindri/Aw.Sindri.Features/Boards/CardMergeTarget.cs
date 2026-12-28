using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's pull request as the forge holds it now, for the merge and for the question before it.</summary>
/// <param name="Pr">The pull request ('owner/name#42').</param>
/// <param name="Link">Its link.</param>
/// <param name="View">What the forge says.</param>
internal sealed record CardMergeTarget(string Pr, string Link, PullView View);
