using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>What one watch may ask for (issue 5730).</summary>
[Lane(TestLane.Unit)]
public sealed class WatchMateValidatorTests
{
    [Theory]
    [InlineData(-1L, null)]
    [InlineData(null, 0d)]
    [InlineData(null, -1d)]
    public void A_cursor_below_zero_or_a_wait_that_is_not_positive_is_refused(long? after, double? seconds)
    {
        var checkedRequest = new WatchMateValidator().Validate(new WatchMateRequest(after, seconds is { } wait ? TimeSpan.FromSeconds(wait) : null));

        Assert.True(checkedRequest.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, checkedRequest.Error.Code);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0L, 1d)]
    public void No_cursor_no_limit_and_a_cursor_of_zero_pass(long? after, double? seconds) =>
        Assert.True(new WatchMateValidator().Validate(new WatchMateRequest(after, seconds is { } wait ? TimeSpan.FromSeconds(wait) : null)).IsSuccess);
}
