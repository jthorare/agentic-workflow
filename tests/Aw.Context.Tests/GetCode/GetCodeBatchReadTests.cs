namespace Aw.Context.Tests.GetCode;

/// <summary>
/// Issue 5500: the lexical rules read their candidate files in batches. One read per file is one git process per file with the
/// real reader, and 100 of those took the code lens past 10 s on macOS.
/// </summary>
public sealed class GetCodeBatchReadTests
{
    private const int Extra = 105;

    private static Dictionary<string, string> ManyTests()
    {
        var files = new Dictionary<string, string>(CodeWorld.Files, StringComparer.Ordinal);
        for (var i = 0; i < Extra; i++)
        {
            files["tests/gen/g" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + ".test.ts"] = "import { sharedLink } from '../../src/sharing/links';";
        }

        return files;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_candidate_files_are_read_in_batches_not_one_read_each()
    {
        CountingRepo? counting = null;
        using var code = new CodeWorld(ManyTests(), decorateRepo: inner => counting = new CountingRepo(inner));
        _ = await code.ImportSharing();

        var view = (await code.Code()).Value;

        Assert.True(view.Lexical.Sum(l => l.Read) >= Extra, "every candidate was read");
        Assert.Equal(0, counting!.Singles);
        Assert.InRange(counting.Batches, 1, 2);   // 250 files a batch: one for the test candidates, one for the schema files
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_batch_that_fails_falls_back_to_one_read_a_file_and_gives_the_same_answer()
    {
        using var plain = new CodeWorld(ManyTests());
        _ = await plain.ImportSharing();
        var expected = (await plain.Code()).Value;
        CountingRepo? counting = null;
        using var code = new CodeWorld(ManyTests(), decorateRepo: inner => counting = new CountingRepo(inner, static _ => true));
        _ = await code.ImportSharing();

        var view = (await code.Code()).Value;

        Assert.Equal(expected.Tests.Select(t => t.Path), view.Tests.Select(t => t.Path), StringComparer.Ordinal);
        Assert.Equal(expected.Data.Files.Select(f => f.Path), view.Data.Files.Select(f => f.Path), StringComparer.Ordinal);
        Assert.True(counting!.Singles >= Extra);
    }
}
