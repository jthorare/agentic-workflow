using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The added lines read out of a zero-context unified diff.</summary>
public sealed class DiffAddedLinesTests
{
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
        var added = DiffAddedLines.Parse(_diff);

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

        var added = DiffAddedLines.Parse(diff);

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

        var added = DiffAddedLines.Parse(diff);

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

        var added = DiffAddedLines.Parse(diff);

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

        var added = DiffAddedLines.Parse(diff);

        Assert.Equal([("f.txt", 1, "++ b/x"), ("f.txt", 2, "secret"), ("h.txt", 1, "z")], added);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_empty_diff_adds_nothing() => Assert.Empty(DiffAddedLines.Parse(string.Empty));
}
