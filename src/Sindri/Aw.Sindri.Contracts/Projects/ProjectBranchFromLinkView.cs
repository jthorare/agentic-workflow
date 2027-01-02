namespace Aw.Sindri.Contracts.Projects;

/// <summary>One branch that an emptied branch list got back from a link in the same change (#4564).</summary>
/// <param name="Branch">The branch chip text (owner/name:branch, trailing * for a prefix).</param>
/// <param name="Link">The link that named it.</param>
public sealed record ProjectBranchFromLinkView(string Branch, string Link);
