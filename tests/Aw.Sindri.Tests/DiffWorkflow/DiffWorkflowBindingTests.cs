using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Tests.DiffWorkflow;

/// <summary>GET /sindri/workflows/{slug}/diff?from=&amp;to= binds a slug and two whole revisions; anything else is invalid input before the read (#2977).</summary>
[Lane(TestLane.Unit)]
public sealed class DiffWorkflowBindingTests
{
    [Fact]
    public void A_slug_and_two_revisions_make_the_request()
    {
        var bound = WorkflowDiffEndpoint.Bind("morning-check", "1", "2");

        Assert.True(bound.IsSuccess);
        Assert.Equal(("morning-check", 1, 2), (bound.Value.Slug.Value, bound.Value.From, bound.Value.To));
    }

    [Theory]
    [InlineData(null, "2")]
    [InlineData("1", null)]
    [InlineData(null, null)]
    public void A_missing_revision_is_invalid_input_that_says_how_to_ask(string? from, string? to)
    {
        var bound = WorkflowDiffEndpoint.Bind("morning-check", from, to);

        Assert.True(bound.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, bound.Error.Code);
        Assert.Contains("from=", bound.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0", "2")]
    [InlineData("1", "-1")]
    [InlineData("soon", "2")]
    [InlineData("1", "latest")]
    [InlineData("1.5", "2")]
    public void A_revision_that_is_not_a_whole_number_of_1_or_more_is_invalid_input_that_quotes_it(string from, string to)
    {
        var bound = WorkflowDiffEndpoint.Bind("morning-check", from, to);

        Assert.True(bound.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, bound.Error.Code);
        Assert.Contains((from is "0" or "soon" or "1.5" ? from : to) + "' is not a revision", bound.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_slug_of_the_wrong_shape_is_invalid_input()
    {
        var bound = WorkflowDiffEndpoint.Bind("Not A Slug", "1", "2");

        Assert.True(bound.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, bound.Error.Code);
    }
}
