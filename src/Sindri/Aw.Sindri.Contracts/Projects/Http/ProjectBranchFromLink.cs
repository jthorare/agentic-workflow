namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>A branch that an emptied branch list got back from a GitHub link in the same change (#4564).</summary>
/// <param name="Branch">The branch chip text (owner/name:branch, trailing * for a prefix).</param>
/// <param name="Link">The GitHub link that named it.</param>
public sealed record ProjectBranchFromLink(string Branch, string Link);
