using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>The Files pane (#5525 R2): files that fold, the big-diff budget, Viewed marks on a file and on a folder, the folder tree and opening a file from it.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewFilesTests
{
    private static ReviewDiffFileView File(string path, int lines = 3, string? patch = null) =>
        new(path, "modified", PreviousPath: null, Similarity: null, lines, Deletions: 0, patch ?? Patch(lines), Omitted: null, Note: null, "https://github.com/acme/api/blob/x/" + path);

    private static string Patch(int lines) => string.Create(CultureInfo.InvariantCulture, $"@@ -1,{lines} +1,{lines} @@\n") + string.Join('\n', Enumerable.Range(0, lines).Select(static i => "+line " + i.ToString(CultureInfo.InvariantCulture)));

    private static ReviewDiffView Diff(params ReviewDiffFileView[] files) => new("ready", Text: null, files.Length, Capped: false, [new ReviewDiffGroupView("Core", Folded: false, files)]);

    private static ReviewDiffViewModel Shown(ReviewDiffView diff, IReadOnlyDictionary<string, string>? viewed = null)
    {
        var vm = new ReviewDiffViewModel();
        vm.Show(diff, viewed);
        return vm;
    }

    private static string Shape(ReviewDiffRow row) => row switch
    {
        ReviewDiffGroupRow g => "G " + g.Group.Name,
        ReviewDiffFileRow f => "F " + f.File.Path,
        ReviewDiffHunkRow => "H",
        ReviewDiffLineRow => "L",
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    [Fact]
    public void A_file_starts_open_while_the_files_before_it_hold_less_than_the_budget()
    {
        Assert.Equal([false, false, true], ReviewAutoFold.Folds([1000, 1000, 1000]));
        Assert.Equal([false, true], ReviewAutoFold.Folds([5000, 10]));
        Assert.Empty(ReviewAutoFold.Folds([]));
    }

    [Fact]
    public void Files_past_the_budget_start_folded_to_their_header_and_the_diff_says_so()
    {
        var diff = Shown(Diff(File("A.cs", 1000), File("B.cs", 1000), File("C.cs", 1000)));

        Assert.Equal(["G Core", "F A.cs", "H", "L"], diff.Rows.Take(4).Select(Shape), StringComparer.Ordinal);
        Assert.Equal(1, diff.Rows.Count(static r => r is ReviewDiffFileRow { File.IsFolded: true }));
        var folded = diff.Rows.OfType<ReviewDiffFileRow>().Single(static r => r.File.IsFolded);
        Assert.Equal(("C.cs", true), (folded.File.Path, folded.IsLast));
        Assert.Equal("1 of 3 files start folded to keep this diff light. Open one to read it.", diff.AutoFoldedText);
    }

    [Fact]
    public void Files_of_a_folded_group_count_toward_the_budget_so_opening_the_group_shows_folded_files()
    {
        var files = new[] { File("A.cs", 1000), File("B.cs", 1000), File("C.cs", 1000) };
        var diff = Shown(new ReviewDiffView("ready", Text: null, files.Length, Capped: false, [new ReviewDiffGroupView("Low priority", Folded: true, files)]));

        Assert.Equal([false, false, true], diff.Groups.SelectMany(static g => g.Files).Select(static f => f.IsFolded));
        Assert.Equal("1 of 3 files start folded to keep this diff light. Open one to read it.", diff.AutoFoldedText);
    }

    [Fact]
    public void A_file_left_out_by_size_gets_a_new_stamp_when_its_counts_change()
    {
        static ReviewDiffFileView Big(int additions) => new("gen/schema.json", "modified", PreviousPath: null, Similarity: null, additions, Deletions: 0, Patch: null, "tooLarge", Note: null, "https://github.com/acme/api/blob/x/gen/schema.json");

        Assert.NotEqual(ReviewFileFingerprint.Of(Big(9000)), ReviewFileFingerprint.Of(Big(9001)), StringComparer.Ordinal);
        Assert.Equal(ReviewFileFingerprint.Of(Big(9000)), ReviewFileFingerprint.Of(Big(9000)), StringComparer.Ordinal);
    }

    [Fact]
    public void A_deleted_file_hidden_behind_Show_costs_the_budget_nothing()
    {
        var deleted = new ReviewDiffFileView("Old.cs", "removed", PreviousPath: null, Similarity: null, Additions: 0, Deletions: 2000, Patch(2000), "deleted", Note: null, "https://github.com/acme/api/blob/x/Old.cs");
        var diff = Shown(Diff(deleted, File("A.cs"), File("B.cs")));

        Assert.False(diff.HasAutoFolded);
    }

    [Fact]
    public void Clearing_a_Viewed_mark_leaves_the_card_folded()
    {
        var diff = Shown(Diff(File("A.cs")));
        var file = diff.Groups[0].Files[0];
        file.IsViewed = true;
        file.IsViewed = false;

        Assert.True(file.IsFolded);
    }

    [Fact]
    public void A_folder_row_names_whether_it_is_open()
    {
        Assert.Equal("Folder src, open, 1 of 2 files viewed", Labels.ReviewTreeRowName("src", isFolder: true, expanded: true, 1, 2));
        Assert.Equal("Folder src, folded, 1 of 2 files viewed", Labels.ReviewTreeRowName("src", isFolder: true, expanded: false, 1, 2));
    }

    [Fact]
    public void A_small_diff_folds_nothing_and_says_nothing()
    {
        var diff = Shown(Diff(File("A.cs"), File("B.cs")));

        Assert.False(diff.HasAutoFolded);
        Assert.All(diff.Groups.SelectMany(static g => g.Files), static f => Assert.False(f.IsFolded));
    }

    [Fact]
    public void Folding_a_file_drops_its_lines_and_unfolding_brings_them_back_with_the_other_files_rows_in_place()
    {
        var diff = Shown(Diff(File("A.cs"), File("B.cs")));
        var before = diff.Rows.Select(Shape).ToList();
        var a = diff.Groups[0].Files[0];

        a.IsFolded = true;

        Assert.Equal(["G Core", "F A.cs", "F B.cs", "H", "L", "L", "L"], diff.Rows.Select(Shape), StringComparer.Ordinal);
        Assert.True(diff.Rows.OfType<ReviewDiffFileRow>().First().IsLast);
        a.IsFolded = false;
        Assert.Equal(before, diff.Rows.Select(Shape), StringComparer.Ordinal);
    }

    [Fact]
    public void Marking_a_file_Viewed_folds_it_and_clearing_the_mark_leaves_it_folded_and_each_change_is_announced_once()
    {
        var diff = Shown(Diff(File("A.cs"), File("B.cs")));
        var changes = 0;
        diff.ViewedChanged += (_, _) => changes++;
        var a = diff.Groups[0].Files[0];

        a.IsViewed = true;
        Assert.Equal((true, 1), (a.IsFolded, changes));
        Assert.Equal(["A.cs"], diff.ViewedStamps().Keys, StringComparer.Ordinal);

        a.IsViewed = false;
        Assert.Equal((true, 2), (a.IsFolded, changes));
        Assert.Empty(diff.ViewedStamps());
    }

    [Fact]
    public void A_stored_mark_holds_while_the_files_diff_is_the_same_and_drops_when_it_changed()
    {
        var first = Shown(Diff(File("A.cs"), File("B.cs")));
        first.Groups[0].Files[0].IsViewed = true;
        first.Groups[0].Files[1].IsViewed = true;
        var marks = first.ViewedStamps();

        var again = Shown(Diff(File("A.cs"), File("B.cs", patch: Patch(7))), marks);

        var files = again.Groups[0].Files;
        Assert.Equal((true, true), (files[0].IsViewed, files[0].IsFolded));
        Assert.Equal((false, false), (files[1].IsViewed, files[1].IsFolded));
    }

    [Fact]
    public void A_Viewed_file_starts_folded_and_does_not_count_toward_the_budget()
    {
        var first = Shown(Diff(File("A.cs", 1400), File("B.cs", 1400)));
        first.Groups[0].Files[0].IsViewed = true;

        var again = Shown(Diff(File("A.cs", 1400), File("B.cs", 1400)), first.ViewedStamps());

        Assert.All(again.Groups[0].Files, static f => Assert.Equal(f.IsViewed, f.IsFolded));
        Assert.False(again.HasAutoFolded);
    }

    [Fact]
    public void The_tree_runs_single_folder_chains_together_and_lists_folders_before_files()
    {
        var nodes = ReviewFileTree.Build(["src/a/b/X.cs", "src/a/b/Y.cs", "README.md", "src/a/c/Z.cs", "docs/guide.md"]);

        Assert.Equal(["docs", "src/a", "README.md"], nodes.Select(static n => n.Name), StringComparer.Ordinal);
        var src = nodes[1];
        Assert.Equal(("src/a", true, 3), (src.Path, src.IsFolder, src.Files.Count));
        Assert.Equal(["b", "c"], src.Children.Select(static n => n.Name), StringComparer.Ordinal);
        Assert.Equal(["src/a/b/X.cs", "src/a/b/Y.cs"], src.Children[0].Files);
    }

    [Fact]
    public void A_folders_Viewed_box_marks_every_file_under_it_then_clears_them_all_with_one_change()
    {
        var diff = Shown(Diff(File("src/A.cs"), File("src/B.cs"), File("top.cs")));
        var changes = 0;
        diff.ViewedChanged += (_, _) => changes++;
        var folder = diff.Tree.Rows.Single(static r => r.IsFolder);

        folder.IsViewed = true;

        Assert.Equal(["src/A.cs", "src/B.cs"], diff.ViewedStamps().Keys.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal((true, 1, "Folder src, open, 2 of 2 files viewed"), (folder.IsViewed, changes, folder.AutomationName));
        Assert.Equal(["G Core", "F src/A.cs", "F src/B.cs", "F top.cs", "H", "L", "L", "L"], diff.Rows.Select(Shape), StringComparer.Ordinal);

        folder.IsViewed = false;

        Assert.Empty(diff.ViewedStamps());
        Assert.Equal((false, 2), (folder.IsViewed, changes));
    }

    [Fact]
    public void A_folder_with_some_files_Viewed_shows_the_count_and_is_not_ticked()
    {
        var diff = Shown(Diff(File("src/A.cs"), File("src/B.cs")));

        diff.Groups[0].Files[0].IsViewed = true;

        var folder = diff.Tree.Rows.Single(static r => r.IsFolder);
        Assert.Equal((false, "1/2"), (folder.IsViewed, folder.ViewedCount));
    }

    [Fact]
    public void Folding_a_folder_in_the_tree_hides_its_rows_and_opening_shows_them()
    {
        var diff = Shown(Diff(File("src/A.cs"), File("top.cs")));
        var folder = diff.Tree.Rows[0];

        folder.IsExpanded = false;
        Assert.Equal(["src", "top.cs"], diff.Tree.Rows.Select(static r => r.Name), StringComparer.Ordinal);

        folder.IsExpanded = true;
        Assert.Equal(["src", "A.cs", "top.cs"], diff.Tree.Rows.Select(static r => r.Name), StringComparer.Ordinal);
    }

    [Fact]
    public void Opening_a_file_from_the_tree_opens_its_folded_group_and_the_file()
    {
        var folded = new ReviewDiffView("ready", Text: null, 2, Capped: false, [new ReviewDiffGroupView("Lockfiles", Folded: true, [File("A.lock"), File("B.lock")])]);
        var diff = Shown(folded);
        diff.Groups[0].Files[1].IsFolded = true;

        Assert.True(diff.RevealFile("B.lock"));

        Assert.Equal((false, false), (diff.Groups[0].IsFolded, diff.Groups[0].Files[1].IsFolded));
        Assert.Contains("F B.lock", diff.Rows.Select(Shape), StringComparer.Ordinal);
        Assert.False(diff.RevealFile("missing.cs"));
    }

    [Fact]
    public void The_keys_walk_a_folded_file_to_its_header_and_skip_it_for_hunks()
    {
        var diff = Shown(Diff(File("A.cs"), File("B.cs")));
        diff.Groups[0].Files[0].IsFolded = true;

        diff.MoveFile(1);
        Assert.Equal(("A.cs", null), (diff.FocusedFile?.Path, diff.FocusedLine));

        diff.MoveHunk(1);
        Assert.Equal("B.cs", diff.FocusedFile?.Path);
    }

    [Fact]
    public void A_big_diff_of_200_files_opens_with_only_the_budgeted_files_in_the_row_list()
    {
        var files = Enumerable.Range(0, 200).Select(static i => File(string.Create(CultureInfo.InvariantCulture, $"src/f{i % 20}/File{i}.cs"), 100)).ToArray();

        var diff = Shown(Diff(files));

        Assert.Equal(15, diff.Groups[0].Files.Count(static f => !f.IsFolded));
        Assert.Equal(1 + 200 + (15 * 101), diff.Rows.Count);
        Assert.Equal(21, diff.Tree.Rows.Count(static r => r.IsFolder));
    }
}
