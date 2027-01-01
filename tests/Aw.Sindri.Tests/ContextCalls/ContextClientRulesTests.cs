using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Host.Commands.Context;

namespace Aw.Sindri.Tests.ContextCalls;

public sealed class ContextClientRulesTests
{
    [Fact, Trait("Lane", "unit")]
    public void Client_matches_the_engine_error_catalogue_and_URL_limits()
    {
        Assert.True(ContextErrors.Attention.SetEquals(ContextApiErrors.Attention));
        Assert.Equal(ContextErrors.QueryInvalid, ContextApiErrors.QueryInvalid);
        Assert.Equal(ContextErrors.HeavyLockBusy, ContextApiErrors.HeavyLockBusy);
        Assert.Equal(ContextErrors.PinLineUnreadable, ContextApiErrors.PinLineUnreadable);
        Assert.Equal(ContextErrors.PageActionSpecInvalid, ContextApiErrors.PageActionSpecInvalid);
        Assert.Equal(QueryRules.MaxDepth, ContextQueryFlags.MaxDepth);
        Assert.Equal(QueryRules.MaxSubgraphGet, ContextQueryFlags.MaxSubgraphGet);
        Assert.Equal(QueryRules.MaxEncodedText, ContextQueryFlags.MaxEncodedText);
        Assert.Equal(QueryRules.RepoMessage, ContextQueryFlags.RepoMessage);
        Assert.Equal(QueryRules.DepthMessage, ContextQueryFlags.DepthMessage);
        Assert.Equal(QueryRules.NodeMessage, ContextQueryFlags.NodeMessage);
        Assert.Equal(QueryRules.ShapeMessage, ContextQueryFlags.ShapeMessage);
        Assert.Equal(QueryRules.ConceptMessage, ContextQueryFlags.ConceptMessage);
        Assert.Equal(DiffRange.Message, ContextQueryFlags.DiffMessage);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData("-1")]
    [InlineData("2")]
    [InlineData("+9")]
    [InlineData("1.5")]
    [InlineData("1000000000000000")]
    public void Depth_accepts_and_clamps_the_same_inputs_as_the_engine(string? input)
    {
        var expected = QueryRules.ParseDepth(input);
        var actual = ContextQueryFlags.ParseDepth(input);
        Assert.Equal(expected.IsError, actual.IsError);
        if (expected.IsError)
        {
            Assert.Equal(expected.Error.Message, actual.Error.Message);
        }
        else
        {
            Assert.Equal(expected.Value, actual.Value);
        }
    }
}
