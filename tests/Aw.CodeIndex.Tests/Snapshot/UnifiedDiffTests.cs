using Aw.CodeIndex.Infrastructure.Snapshot;

namespace Aw.CodeIndex.Tests.Snapshot;

[Trait("Lane", "unit")]
public sealed class UnifiedDiffTests
{
    [Fact]
    public void A_hunk_header_adds_its_head_range_and_a_zero_count_adds_nothing()
    {
        var files = UnifiedDiff.Parse("""
            diff --git a/src/A.cs b/src/A.cs
            --- a/src/A.cs
            +++ b/src/A.cs
            @@ -2 +2 @@ x
            -b
            +B
            @@ -4,2 +3,0 @@
            -d
            -e
            @@ -9,0 +8,3 @@
            +x
            +y
            +z
            """);

        var file = Assert.Single(files);
        Assert.Equal("src/A.cs", file.Path);
        Assert.False(file.Deleted);
        Assert.Equal([2, 8, 9, 10], file.AddedLines);
    }

    [Fact]
    public void A_rename_takes_the_new_path_and_a_deleted_file_adds_nothing()
    {
        var files = UnifiedDiff.Parse("""
            diff --git a/src/Old.cs b/src/New.cs
            similarity index 90%
            rename from src/Old.cs
            rename to src/New.cs
            --- a/src/Old.cs
            +++ b/src/New.cs
            @@ -1 +1 @@
            -a
            +b
            diff --git a/src/Gone.cs b/src/Gone.cs
            deleted file mode 100644
            --- a/src/Gone.cs
            +++ /dev/null
            @@ -1,2 +0,0 @@
            -x
            -y
            """);

        Assert.Equal(["src/Gone.cs", "src/New.cs"], files.Select(f => f.Path), StringComparer.Ordinal);
        Assert.True(files[0].Deleted);
        Assert.Empty(files[0].AddedLines);
        Assert.Equal([1], files[1].AddedLines);
    }

    [Fact]
    public void A_binary_file_and_a_pure_rename_are_left_out()
    {
        var files = UnifiedDiff.Parse("""
            diff --git a/img.png b/img.png
            Binary files a/img.png and b/img.png differ
            diff --git a/src/A.cs b/src/B.cs
            similarity index 100%
            rename from src/A.cs
            rename to src/B.cs
            """);

        Assert.Empty(files);
    }
}
