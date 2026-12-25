using Aw.Sindri.Core.Projects.Sources;

namespace Aw.Sindri.Core.Projects;

/// <summary>Moves the branch shapes of a project's links into its typed branch sources when the project is written (#4499).</summary>
internal static class ProjectLinks
{
    // #4499: a tree link or GitHub's branch search is a typed branch source, so a write stores it there and keeps the other links plain; a link whose branch git would refuse stays a link (and a query still refuses it)
    internal static (IReadOnlyList<string>? Links, List<BranchSource> Branches) Split(IReadOnlyList<string>? links)
    {
        var branches = new List<BranchSource>();
        if (links is null)
        {
            return (null, branches);
        }

        var plain = new List<string>();
        foreach (var link in links)
        {
            if (link is not null && BranchSource.FromLink(link.Trim()) is { } branch && ProjectSourceRules.IsValid(branch))
            {
                branches.Add(branch);
            }
            else
            {
                plain.Add(link!);   // why: a null link reaches LinkError, which refuses it
            }
        }

        return (plain, branches);
    }

    // a change that sends links moves their branch shapes into the typed list: onto the list the change sends, else onto the project's own
    internal static ProjectEdit Split(ProjectAttachedRow project, ProjectEdit edit)
    {
        var (links, linked) = Split(edit.Links);
        return linked.Count == 0
            ? edit
            : edit with { Links = links, Branches = [.. edit.Branches ?? project.Branches ?? [], .. linked] };
    }

    // #4564: when an edit empties Branches while the links (sent or still stored on the project) hold valid branch links, name each distinct branch and the link it came from
    internal static IReadOnlyList<ProjectBranchFromLink>? Refilled(ProjectAttachedRow? project, ProjectEdit edit) =>
        edit.Branches is { Count: 0 } ? CollectBranchLinks(edit.Links ?? project?.Links) : null;

    private static IReadOnlyList<ProjectBranchFromLink>? CollectBranchLinks(IReadOnlyList<string>? links)
    {
        if (links is not { Count: > 0 })
        {
            return null;
        }

        List<ProjectBranchFromLink> moved = [];
        HashSet<(string Repo, string Name, bool Prefix)> seen = [];
        foreach (var link in links)
        {
            if (ValidBranchLink(link) is { } hit && seen.Add((hit.Repo.ToUpperInvariant(), hit.Name, hit.Prefix)))
            {
                moved.Add(new ProjectBranchFromLink(hit.Chip, hit.Link));
            }
        }

        return moved.Count > 0 ? moved : null;
    }

    private static (string Repo, string Name, bool Prefix, string Chip, string Link)? ValidBranchLink(string? link)
    {
        var trimmed = link?.Trim();
        if (string.IsNullOrEmpty(trimmed) || BranchSource.FromLink(trimmed) is not { } branch || !ProjectSourceRules.IsValid(branch))
        {
            return null;
        }

        var repo = branch.Repo.Trim();
        return (repo, branch.Name, branch.IsPrefix, repo + ":" + branch.Name + (branch.IsPrefix ? "*" : string.Empty), trimmed);
    }
}
