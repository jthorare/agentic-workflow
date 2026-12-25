using Aw.Sindri.Core.WaitingNotices;
using Xunit;

namespace Aw.Sindri.Testing.WaitingNotice;

/// <summary>The contract every <see cref="IWaitingMarks"/> honours, run against the fake and the file: a mark is claimed once.</summary>
public abstract class WaitingMarksContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Marks with nothing told.</summary>
    /// <returns>The marks.</returns>
    protected abstract IWaitingMarks Create();

    /// <summary>A second claim returns only what is new, each once.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_mark_is_claimed_once()
    {
        var marks = Create();

        var first = await marks.Claim(["a@1", "b@1"], Token);
        var again = await marks.Claim(["a@1", "c@1", "c@1"], Token);

        Expect.True(first.IsSuccess && first.Value.SequenceEqual(["a@1", "b@1"], StringComparer.Ordinal));
        Expect.True(again.IsSuccess && again.Value.SequenceEqual(["c@1"], StringComparer.Ordinal));
    }
}
