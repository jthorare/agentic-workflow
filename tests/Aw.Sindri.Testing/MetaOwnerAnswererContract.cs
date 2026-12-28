using Aw.Sindri.Core.Home;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>The contract every <see cref="IMetaOwnerAnswerer"/> honours: a good answer is recorded and says so, and a team name the build refuses is refused before anything is written.</summary>
public abstract class MetaOwnerAnswererContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>An answerer whose write succeeds.</summary>
    /// <returns>The answerer.</returns>
    protected abstract IMetaOwnerAnswerer Create();

    /// <summary>A plain answer to a plain team is recorded.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_answer_is_recorded()
    {
        var result = await Create().Answer("aw-dec15", 7, "use 7480", Token);

        Expect.True(!result.IsError);
        Expect.Equal("recorded", result.Value);
    }

    /// <summary>A team name that could climb out of a key is refused.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_team_name_the_build_refuses_is_refused()
    {
        var result = await Create().Answer("a/b", 7, "use 7480", Token);

        Expect.True(result.IsError);
    }
}
