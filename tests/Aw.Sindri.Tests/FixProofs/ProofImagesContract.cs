using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The contract every <see cref="IProofImages"/> honours: only screenshots from before the time go, and the answer is how many went.</summary>
public abstract class ProofImagesContract
{
    private static readonly DateTimeOffset _limit = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Makes the port with one screenshot per time.</summary>
    /// <param name="written">When each screenshot was written.</param>
    /// <returns>The port.</returns>
    internal abstract IProofImages Create(params IReadOnlyList<DateTimeOffset> written);

    [Fact]
    public async Task Only_the_screenshots_from_before_the_time_go()
    {
        var images = Create(_limit.AddDays(-40), _limit.AddSeconds(-1), _limit, _limit.AddDays(1));

        Assert.Equal(2, (await images.DeleteBefore(_limit, Token)).Value);
        Assert.Equal(0, (await images.DeleteBefore(_limit, Token)).Value);
        Assert.Equal(2, (await images.DeleteBefore(_limit.AddDays(2), Token)).Value);
    }

    [Fact]
    public async Task Without_screenshots_it_answers_zero() =>
        Assert.Equal(0, (await Create().DeleteBefore(_limit, Token)).Value);
}
