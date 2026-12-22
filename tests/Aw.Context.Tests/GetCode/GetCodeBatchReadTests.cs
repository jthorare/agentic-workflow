using Aw.Context.Core.Code;

namespace Aw.Context.Tests.GetCode;

/// <summary>
/// Issue 5500: the lexical rules read their candidate files in batches. One read per file is one git process per file with the
/// real reader, and 100 of those took the code lens past 10 s on macOS.
/// </summary>
public sealed class GetCodeBatchReadTests
{
    private const int Extra = 105;

    private static Dictionary<string, string> ManyTests(int extra = Extra, string tail = "")
    {
        var files = new Dictionary<string, string>(CodeWorld.Files, StringComparer.Ordinal);
        for (var i = 0; i < extra; i++)
        {
            files["tests/gen/g" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + ".test.ts"] = "import { sharedLink } from '../../src/sharing/links';" + tail;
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

    [Theory, Trait("Lane", "unit")]
    [InlineData(0)]
    [InlineData(40)]
    public async Task A_batch_that_fails_falls_back_to_one_read_for_each_file_left_and_gives_the_same_answer(int handedBeforeFailure)
    {
        using var plain = new CodeWorld(ManyTests());
        _ = await plain.ImportSharing();
        var expected = (await plain.Code()).Value;
        CountingRepo? counting = null;
        using var code = new CodeWorld(ManyTests(), decorateRepo: inner => counting = new CountingRepo(inner, static _ => true, handedBeforeFailure: handedBeforeFailure));
        _ = await code.ImportSharing();

        var view = (await code.Code()).Value;

        Assert.Equal(expected.Tests.Select(t => t.Path), view.Tests.Select(t => t.Path), StringComparer.Ordinal);
        Assert.Equal(expected.Data.Files.Select(f => f.Path), view.Data.Files.Select(f => f.Path), StringComparer.Ordinal);
        Assert.InRange(counting!.Singles, Extra - handedBeforeFailure, Extra - handedBeforeFailure + 10);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task More_candidates_than_one_batch_holds_are_all_found()
    {
        CountingRepo? counting = null;
        using var code = new CodeWorld(ManyTests(extra: 300), decorateRepo: inner => counting = new CountingRepo(inner));
        _ = await code.ImportSharing();

        var view = (await code.Code()).Value;

        Assert.True(view.Lexical.Sum(l => l.Read) >= 300, "every candidate was read");
        Assert.Equal(0, counting!.Singles);
        Assert.InRange(counting.Batches, 2, 3);   // two for the test candidates, one for the schema files
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_more_than_one_files_searched_text_is_held_at_once()
    {
        CountingRepo? counting = null;
        using var code = new CodeWorld(ManyTests(extra: 12, tail: new string(' ', CodeRules.MaxFileChars)), decorateRepo: inner => counting = new CountingRepo(inner));
        _ = await code.ImportSharing();

        var view = (await code.Code()).Value;

        Assert.True(view.Lexical.Sum(l => l.Read) >= 12, "every candidate was read");
        Assert.InRange(counting!.LargestAnswer, 1, CodeRules.MaxFileChars);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_deadline_in_the_single_reads_after_a_failed_batch_keeps_the_files_already_read()
    {
        const int stallsAt = 60;
        CodeWorld? world = null;
        async Task Stall(int call, CancellationToken token)
        {
            if (call == stallsAt)
            {
                world!.Expire();
                await new TaskCompletionSource().Task.WaitAsync(token);
            }
        }

        using var code = new CodeWorld(ManyTests(), decorateRepo: inner => new CountingRepo(inner, static _ => true, Stall));
        world = code;
        _ = await code.ImportSharing();

        var view = (await code.Code()).Value;

        Assert.InRange(view.Tests.Count, stallsAt - 4, stallsAt + 4);   // up to 4 single reads run at once
    }
}
