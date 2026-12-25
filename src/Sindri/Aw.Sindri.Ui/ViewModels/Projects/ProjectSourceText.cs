using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The typed sources of a project (#4499) as the lines of a form and the chips of a sheet: one branch per line as owner/name:branch, a trailing * for a prefix, one item id per line. The rules are the CLI's: at most 20 of each, and the server checks the rest.</summary>
internal static class ProjectSourceText
{
    /// <summary>What a field read as: the values, or the sentence that says what is wrong.</summary>
    /// <typeparam name="T">The kind of value.</typeparam>
    /// <param name="Value">The values; empty when there is a problem.</param>
    /// <param name="Problem">The sentence for the form, or null when the field is fine.</param>
    internal readonly record struct Reading<T>(IReadOnlyList<T> Value, string? Problem);

    private const int Max = 20;
    private static readonly System.Buffers.SearchValues<char> _hex = System.Buffers.SearchValues.Create("0123456789abcdef");

    /// <summary>The lines of the branches field, and the sheet's chips, for a card's branches.</summary>
    /// <param name="branches">The card's branches, or null.</param>
    /// <returns>One line per branch.</returns>
    internal static IReadOnlyList<string> Lines(IReadOnlyList<ProjectBranchView>? branches) =>
        [.. (branches ?? []).Select(static b => b.Repo + ":" + b.Name + (b.Prefix ? "*" : string.Empty))];

    /// <summary>Both fields read together.</summary>
    /// <param name="Branches">The branches, or null when the field is empty.</param>
    /// <param name="Items">The item ids, or null when the field is empty.</param>
    /// <param name="Problem">The first sentence that says what is wrong, or null.</param>
    internal readonly record struct Typed(IReadOnlyList<ProjectBranchView>? Branches, IReadOnlyList<string>? Items, string? Problem);

    /// <summary>Reads both fields for a new project: an empty field is null (nothing sent).</summary>
    /// <param name="branchesText">The branches field.</param>
    /// <param name="itemsText">The items field.</param>
    /// <returns>The lists, or the problem.</returns>
    internal static Typed Read(string branchesText, string itemsText)
    {
        var (branches, items) = (Branches(branchesText), Items(itemsText));
        return new Typed(branches.Value.Count > 0 ? branches.Value : null, items.Value.Count > 0 ? items.Value : null, branches.Problem ?? items.Problem);
    }

    /// <summary>The chips of a card: its branch lines, then its items (each with its title and id tooltip when known, else the bare id).</summary>
    /// <param name="branches">The card's branches, or null.</param>
    /// <param name="items">The card's item ids, or null.</param>
    /// <param name="itemTitles">Resolved item titles by id, or null.</param>
    /// <returns>One chip each.</returns>
    internal static IReadOnlyList<ProjectSourceChip> Chips(
        IReadOnlyList<ProjectBranchView>? branches,
        IReadOnlyList<string>? items,
        IReadOnlyDictionary<string, string>? itemTitles = null) =>
        [.. Lines(branches).Select(static line => new ProjectSourceChip(line)), .. (items ?? []).Select(id => ItemChip(id, itemTitles))];

    private static ProjectSourceChip ItemChip(string id, IReadOnlyDictionary<string, string>? itemTitles) =>
        itemTitles is not null && itemTitles.TryGetValue(id, out var title)
            ? new ProjectSourceChip(title, Tooltip: id)
            : new ProjectSourceChip(id);

    /// <summary>The GitHub tree or branch-search links in <paramref name="links"/> paired with the branch chip text each names (#4564).</summary>
    /// <param name="links">The saved links.</param>
    /// <returns>Each matched branch and link pair in order.</returns>
    internal static IReadOnlyList<(string Branch, string Url)> BranchesFromLinks(IReadOnlyList<string> links)
    {
        List<(string Branch, string Url)> found = [];
        foreach (var link in links)
        {
            var trimmed = link.Trim();
            if (BranchFromLink(trimmed) is { } branch)
            {
                found.Add((branch, trimmed));
            }
        }

        return found;
    }

    private static string? BranchFromLink(string url)
    {
        if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Fragment.Length > 0)
        {
            return null;
        }

        string[] parts = [.. uri.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString)];
        return parts is [{ Length: > 0 } owner, { Length: > 0 } name, ..] ? BranchOf(owner + "/" + name, parts[2..], uri.Query) : null;
    }

    private static string? BranchOf(string repo, string[] rest, string query) =>
        query.Length == 0 ? TreeBranch(repo, rest) : PrefixBranch(repo, rest, query);

    private static string? TreeBranch(string repo, string[] rest) =>
        rest.Length >= 2 && string.Equals(rest[0], "tree", StringComparison.Ordinal) ? repo + ":" + string.Join('/', rest[1..]) : null;

    private static string? PrefixBranch(string repo, string[] rest, string query)
    {
        const string Query = "?query=";
        if (rest.Length != 2 || !string.Equals(rest[0], "branches", StringComparison.Ordinal) || !string.Equals(rest[1], "all", StringComparison.Ordinal))
        {
            return null;
        }

        var prefix = query.StartsWith(Query, StringComparison.Ordinal) && !query.Contains('&', StringComparison.Ordinal) ? Uri.UnescapeDataString(query[Query.Length..]) : string.Empty;
        return prefix.Length > 0 ? repo + ":" + prefix + "*" : null;
    }

    /// <summary>Reads the branches field.</summary>
    /// <param name="text">The field, one branch per line.</param>
    /// <returns>The branches (none when the field is empty), or the sentence that says what is wrong.</returns>
    internal static Reading<ProjectBranchView> Branches(string text)
    {
        var lines = Split(text);
        if (lines.Length > Max)
        {
            return Bad<ProjectBranchView>(Labels.ProjectSourcesTooMany(lines.Length));
        }

        var branches = new List<ProjectBranchView>();
        foreach (var line in lines)
        {
            if (One(line) is not { } branch)
            {
                return Bad<ProjectBranchView>(Labels.ProjectBranchLineBad(line));
            }

            branches.Add(branch);
        }

        return new Reading<ProjectBranchView>(branches, Problem: null);
    }

    /// <summary>Reads the items field.</summary>
    /// <param name="text">The field, one item id per line.</param>
    /// <returns>The ids (none when the field is empty), or the sentence that says what is wrong.</returns>
    internal static Reading<string> Items(string text)
    {
        var lines = Split(text);
        return lines.Length > Max ? Bad<string>(Labels.ProjectSourcesTooMany(lines.Length))
            : lines.FirstOrDefault(static l => !IsItemId(l)) is { } bad ? Bad<string>(Labels.ProjectItemLineBad(bad))
            : new Reading<string>(lines, Problem: null);
    }

    private static string[] Split(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // a repo has no ':' and neither has a branch name, so the first ':' splits them
    private static ProjectBranchView? One(string line)
    {
        var colon = line.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0 || line[..colon].Split('/') is not [{ Length: > 0 }, { Length: > 0 }])
        {
            return null;
        }

        var name = line[(colon + 1)..];
        var prefix = name.EndsWith('*');
        name = prefix ? name[..^1] : name;
        return name.Length == 0 || name.Contains('*', StringComparison.Ordinal) ? null : new ProjectBranchView(line[..colon], name, prefix);
    }

    private static bool IsItemId(string value) =>
        value.Length == 36 && value.StartsWith("ITM-", StringComparison.Ordinal) && value.AsSpan(4).IndexOfAnyExcept(_hex) < 0;

    private static Reading<T> Bad<T>(string sentence) => new([], sentence);
}
