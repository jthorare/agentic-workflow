using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Issue 6774, F7: what goes in first when a diff doesn't fit one step's output.</summary>
[Lane(TestLane.Unit)]
public sealed class PrDiffTests
{
    private static PrFile File(string path, int size = 100) => new(path, new string('a', size));

    [Fact]
    public void Code_goes_in_before_tests_before_golden_files_and_lock_files_stay_out_first()
    {
        PrFile[] files = [File("src/a.lock.json"), File("tests/Golden/x.json"), File("tests/ATests.cs"), File("src/a.cs")];
        var (_, everything, _) = PrDiff.Fit(files, int.MaxValue);

        string Out(int fitting) => string.Join(' ', PrDiff.Fit(files, fitting * PrDiff.Stored(new string('a', 100))).Unread);

        Assert.Empty(everything);
        Assert.Equal(("src/a.lock.json", "tests/Golden/x.json src/a.lock.json", "tests/ATests.cs tests/Golden/x.json src/a.lock.json"), (Out(3), Out(2), Out(1)));
    }

    [Fact]
    public void A_file_that_does_not_fit_is_left_out_whole_and_a_smaller_one_still_goes_in()
    {
        var (diff, unread, size) = PrDiff.Fit([File("src/big.cs", 5000), File("src/small.cs"), new PrFile("img.png", "Binary files differ", Binary: true)], 1000);

        Assert.Equal(["src/big.cs", "img.png"], unread, StringComparer.Ordinal);
        Assert.Equal(PrDiff.Stored(new string('a', 5000)) + PrDiff.Stored(new string('a', 100)), size);
        Assert.StartsWith("aaa", diff, StringComparison.Ordinal);
    }

    [Fact]
    public void The_size_counts_the_escapes_the_store_writes() => Assert.True(PrDiff.Stored("<<<<") > 20);
}
