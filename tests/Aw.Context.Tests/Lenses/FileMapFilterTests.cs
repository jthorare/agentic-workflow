using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Lenses;
using Aw.Context.Testing.Graph;
using Aw.Context.Testing.Map;
using Aw.Kernel;

namespace Aw.Context.Tests.Lenses;

/// <summary>A file-map filter searches every path of the repo (#3675): best match first, the matches capped, the totals the whole repo's.</summary>
public sealed class FileMapFilterTests
{
    private static readonly ContextRepoName _repo = ContextRepoName.From(FixtureMap.Repo);
    private static readonly FileMapBasis _basis = new("v13", "7c3e1a2");

    private static Result<FileMapView> Find(string[] files, string? filter, string path = "", bool unmapped = false, int? limit = null) =>
        FileMapBuilder.Build(_basis, new FileMapQuery(_repo, path, unmapped, Draft: false, Cursor: null, limit) { Filter = filter }, files, new GraphBuilder().Build());

    [Fact, Trait("Lane", "unit")]
    public void Matches_rank_exact_name_then_name_prefix_then_name_substring_then_directory_then_the_shorter_path()
    {
        string[] files = ["tab/readme.md", "src/mytab.ts", "lib/old/tabs.ts", "src/tabs.ts", "src/tab", "src/other.ts"];

        var view = Find(files, "tab").Value;

        Assert.Equal(["src/tab", "src/tabs.ts", "lib/old/tabs.ts", "src/mytab.ts", "tab/readme.md"], view.Entries.Select(e => e.Path), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_hit_is_a_file_entry_with_its_full_path_and_its_bare_name_whatever_directory_was_asked_for()
    {
        var view = Find(["docs/a.md", "src/tabs/TabManager.ts"], "TABMANAGER", path: "docs/").Value;

        var hit = Assert.Single(view.Entries);
        Assert.Equal(("TabManager.ts", "src/tabs/TabManager.ts", FileEntryType.File), (hit.Name, hit.Path, hit.Type));
        Assert.Equal(("", null), (view.Path, view.NextCursor));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_matches_are_capped_and_the_view_holds_the_match_count_and_the_repos_file_count()
    {
        var files = Enumerable.Range(0, 350).Select(i => string.Create(CultureInfo.InvariantCulture, $"{(i < 300 ? "gen" : "other")}/f{i:D3}.ts")).ToArray();

        var view = Find(files, "gen/").Value;

        Assert.Equal((200, 300, 350), (view.Entries.Count, view.Total, view.Totals.Files));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_limit_caps_the_matches_below_the_default()
    {
        var view = Find([.. Enumerable.Range(0, 30).Select(i => string.Create(CultureInfo.InvariantCulture, $"gen/f{i:D2}.ts"))], "gen/", limit: 5).Value;

        Assert.Equal((5, 30), (view.Entries.Count, view.Total));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_filter_that_matches_nothing_is_an_empty_answer_not_an_error()
    {
        var view = Find(["src/a.ts"], "zzzz").Value;

        Assert.Equal((0, 0, 1), (view.Entries.Count, view.Total, view.Totals.Files));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_blank_filter_lists_the_directory_as_before()
    {
        var view = Find(["src/a.ts", "b.ts"], "  ").Value;

        Assert.Equal(["src/", "b.ts"], view.Entries.Select(e => e.Path), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void With_unmapped_only_a_filter_keeps_the_files_that_are_not_mapped()
    {
        var view = Find(["src/a.ts", "src/b.ts"], "src/", unmapped: true).Value;

        Assert.Equal(["src/a.ts", "src/b.ts"], view.Entries.Select(e => e.Path), StringComparer.Ordinal);
    }
}
