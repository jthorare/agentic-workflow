using Aw.Kernel;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The added lines read out of a zero-context unified diff.</summary>
public sealed class DiffAddedLinesTests
{
    private static readonly ErrorDefinition _unplaced = new("TEST-DIFF-001", ErrorKind.Unavailable, "unplaced");

    private static readonly string _diff = string.Join(
        "\n",
        "diff --git a/src/A.cs b/src/A.cs",
        "index 111..222 100644",
        "--- a/src/A.cs",
        "+++ b/src/A.cs",
        "@@ -3,0 +4,2 @@ class A",
        "+first",
        "+second",
        "@@ -10 +12 @@ class A",
        "-old",
        "+replaced",
        "diff --git a/gone.txt b/gone.txt",
        "deleted file mode 100644",
        "--- a/gone.txt",
        "+++ /dev/null",
        "@@ -1 +0,0 @@",
        "-bye",
        "diff --git a/new.txt b/new.txt",
        "new file mode 100644",
        "--- /dev/null",
        "+++ b/new.txt",
        "@@ -0,0 +1 @@",
        "+hello");

    [Fact, Trait("Lane", "unit")]
    public void Each_added_line_carries_its_file_and_its_line_number_in_the_new_file()
    {
        var added = Parse(_diff);

        Assert.Equal([("src/A.cs", 4, "first"), ("src/A.cs", 5, "second"), ("src/A.cs", 12, "replaced"), ("new.txt", 1, "hello")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_content_line_that_reads_like_a_file_header_is_an_added_line_of_the_same_file()
    {
        var diff = string.Join(
            "\n",
            "diff --git a/f.txt b/f.txt",
            "index 111..222 100644",
            "--- a/f.txt",
            "+++ b/f.txt",
            "@@ -1,0 +2,2 @@",
            "+++ b/g.txt",
            "+secret");

        var added = Parse(diff);

        Assert.Equal([("f.txt", 2, "++ b/g.txt"), ("f.txt", 3, "secret")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_content_line_that_reads_like_a_header_with_no_b_prefix_keeps_the_lines_after_it()
    {
        var diff = string.Join(
            "\n",
            "diff --git a/n.txt b/n.txt",
            "new file mode 100644",
            "index 000..222",
            "--- /dev/null",
            "+++ b/n.txt",
            "@@ -0,0 +1,2 @@",
            "+++ x",
            "+secret");

        var added = Parse(diff);

        Assert.Equal([("n.txt", 1, "++ x"), ("n.txt", 2, "secret")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_removed_and_an_added_line_that_read_like_a_header_pair_inside_one_hunk_keep_the_file()
    {
        var diff = string.Join(
            "\n",
            "diff --git a/f.txt b/f.txt",
            "index 111..222 100644",
            "--- a/f.txt",
            "+++ b/f.txt",
            "@@ -2 +2 @@",
            "--- x",
            "+++ b/evil",
            "@@ -5,0 +6 @@",
            "+after");

        var added = Parse(diff);

        Assert.Equal([("f.txt", 2, "++ b/evil"), ("f.txt", 6, "after")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_removed_line_that_reads_like_an_old_file_header_inside_a_hunk_keeps_the_file_and_the_lines_after_it()
    {
        var diff = string.Join(
            "\n",
            "diff --git a/f.txt b/f.txt",
            "index 111..222 100644",
            "--- a/f.txt",
            "+++ b/f.txt",
            "@@ -1 +1,2 @@",
            "--- a/x",
            "\\ No newline at end of file",
            "+++ b/x",
            "+secret",
            "\\ No newline at end of file",
            "diff --git a/h.txt b/h.txt",
            "--- a/h.txt",
            "+++ b/h.txt",
            "@@ -0,0 +1 @@",
            "+z");

        var added = Parse(diff);

        Assert.Equal([("f.txt", 1, "++ b/x"), ("f.txt", 2, "secret"), ("h.txt", 1, "z")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_empty_diff_adds_nothing() => Assert.Empty(Parse(string.Empty));

    [Fact, Trait("Lane", "unit")]
    public void A_quoted_new_file_header_is_unquoted_to_its_path()
    {
        var diff = string.Join(
            "\n",
            "diff --git \"a/q\\\"x\\tc\\\\d\\303\\251.txt\" \"b/q\\\"x\\tc\\\\d\\303\\251.txt\"",
            "new file mode 100644",
            "--- /dev/null",
            "+++ \"b/q\\\"x\\tc\\\\d\\303\\251.txt\"",
            "@@ -0,0 +1 @@",
            "+secret");

        var added = Parse(diff);

        Assert.Equal([("q\"x\tc\\d\u00e9.txt", 1, "secret")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_added_line_under_a_new_file_header_the_parser_does_not_read_fails_the_parse()
    {
        var diff = string.Join(
            "\n",
            "diff --git a/w b/w",
            "--- a/w",
            "+++ weird",
            "@@ -0,0 +1 @@",
            "+x");

        var added = DiffAddedLines.Parse(diff, _unplaced);

        Assert.True(added.IsError);
        Assert.Equal(_unplaced.Code, added.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("\"b/a\\qb\"")]   // an escape git doesn't write
    [InlineData("\"b/abc")]         // the quote never closes
    [InlineData("\"b/abc\\")]       // the line ends inside an escape
    [InlineData("\"abc\"")]         // a quoted name without 'b/'
    public void An_added_line_under_a_quoted_header_the_parser_does_not_read_fails_the_parse(string name)
    {
        var diff = string.Join('\n', "diff --git a/w b/w", "--- a/w", $"+++ {name}", "@@ -0,0 +1 @@", "+x");

        var added = DiffAddedLines.Parse(diff, _unplaced);

        Assert.True(added.IsError);
        Assert.Equal(_unplaced.Code, added.Error.Code);
        Assert.Contains($"+++ {name}", added.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_added_line_in_a_file_with_no_new_file_header_fails_the_parse()
    {
        var diff = string.Join(
            "\n",
            "diff --git a/w b/w",
            "index 111..222 100644",
            "@@ -0,0 +1 @@",
            "+x");

        var added = DiffAddedLines.Parse(diff, _unplaced);

        Assert.True(added.IsError);
        Assert.Equal(_unplaced.Code, added.Error.Code);
    }

    // A hunk whose header promises more added lines than arrive before it ends: the lines after the cut would be dropped, so the parse fails.
    [Theory, Trait("Lane", "unit")]
    [InlineData("@@ -2,3 +2,3 @@ a|-b|+B1||-c|+MADEUP")]            // an empty line: a blank context line under diff.suppressBlankEmpty
    [InlineData("@@ -0,0 +1,2 @@|+one| context|+two")]              // a context line with no old line left
    [InlineData("@@ -0,0 +1,2 @@|+one|@@ -5,0 +7 @@|+x")]           // the next hunk header
    [InlineData("@@ -0,0 +1,2 @@|+one|diff --git a/g b/g|--- a/g|+++ b/g|@@ -0,0 +1 @@|+x")]   // the next file header
    [InlineData("@@ -0,0 +1,2 @@|+one")]                            // the end of the diff
    [InlineData("@@ -0,0 +1,2 @@|+one|")]                           // the end of the diff after a line break
    public void A_hunk_that_ends_with_added_lines_still_owed_fails_the_parse(string hunk)
    {
        string[] lines = ["diff --git a/f.txt b/f.txt", "index 111..222 100644", "--- a/f.txt", "+++ b/f.txt", .. hunk.Split('|')];
        var diff = string.Join('\n', lines);

        var added = DiffAddedLines.Parse(diff, _unplaced);

        Assert.True(added.IsError, "the parse dropped the added lines after the cut");
        Assert.Equal(_unplaced.Code, added.Error.Code);
        Assert.DoesNotContain("MADEUP", added.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_last_hunk_with_every_added_line_and_a_no_newline_marker_parses_with_or_without_a_final_line_break()
    {
        var diff = string.Join('\n', "diff --git a/f.txt b/f.txt", "index 111..222 100644", "--- a/f.txt", "+++ b/f.txt", "@@ -1 +1,2 @@", "-old", "+one", "+two", "\\ No newline at end of file");

        Assert.Equal([("f.txt", 1, "one"), ("f.txt", 2, "two")], Parse(diff));
        Assert.Equal([("f.txt", 1, "one"), ("f.txt", 2, "two")], Parse(diff + "\n"));
    }

    [Fact, Trait("Lane", "unit")]
    public void An_added_line_after_its_hunk_is_full_fails_the_parse()
    {
        var diff = string.Join("\n", "diff --git a/f.txt b/f.txt", "index 111..222 100644", "--- a/f.txt", "+++ b/f.txt", "@@ -0,0 +1 @@", "+one", "+MADEUP");

        var added = DiffAddedLines.Parse(diff, _unplaced);

        Assert.True(added.IsError, "the parse dropped an added line outside every hunk");
        Assert.Equal(_unplaced.Code, added.Error.Code);
        Assert.DoesNotContain("MADEUP", added.Error.Message, StringComparison.Ordinal);
    }

    // A count or a line number past int, one that isn't a number, or a side that is missing: never read as 0.
    [Theory, Trait("Lane", "unit")]
    [InlineData("@@ -0,0 +1,4294967296 @@ MADEUP")]
    [InlineData("@@ -1,4294967296 +1 @@ MADEUP")]
    [InlineData("@@ -0,0 +4294967296 @@ MADEUP")]
    [InlineData("@@ -0,0 +1,x @@ MADEUP")]
    [InlineData("@@ -0,0 @@ MADEUP")]
    public void A_hunk_header_whose_numbers_do_not_parse_fails_the_parse(string hunk)
    {
        var diff = string.Join('\n', "diff --git a/f.txt b/f.txt", "index 111..222 100644", "--- a/f.txt", "+++ b/f.txt", hunk, "+one");

        var added = DiffAddedLines.Parse(diff, _unplaced);

        Assert.True(added.IsError, "the parse read a hunk header it can't count");
        Assert.Equal(_unplaced.Code, added.Error.Code);
        Assert.StartsWith("diff line 5 is a hunk header", added.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("MADEUP", added.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_deleted_file_with_no_added_line_still_parses() =>
        Assert.Empty(Parse(string.Join("\n", "diff --git a/g b/g", "deleted file mode 100644", "--- a/g", "+++ /dev/null", "@@ -1 +0,0 @@", "-bye")));

    private static IReadOnlyList<(string Path, int Line, string Text)> Parse(string diff)
    {
        var added = DiffAddedLines.Parse(diff, _unplaced);
        Assert.False(added.IsError, added.IsError ? added.Error.Message : null);
        return added.Value;
    }
}
