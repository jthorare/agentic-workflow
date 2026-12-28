using System.Text;
using Aw.Sindri.Infrastructure.Launch.Usage;

namespace Aw.Sindri.Tests.Proxy;

public sealed class ProxyUsageTests
{
    [Theory]
    [Trait("Lane", "unit")]
    [InlineData("{}")]
    [InlineData("""{"input_tokens":2}""")]
    [InlineData("""{"output_tokens":0}""")]
    [InlineData("""{"input_tokens":"1","output_tokens":0}""")]
    [InlineData("""{"input_tokens":1,"output_tokens":-1}""")]
    [InlineData("""{"input_tokens":1,"output_tokens":1.5}""")]
    public void IncompleteOrInvalidCounts_RequireEstimate(string usage)
    {
        var reader = new ProxyUsage(events: false);
        reader.Feed(Encoding.UTF8.GetBytes($$"""{"model":"gpt-5","usage":{{usage}}}"""));
        Assert.Null(reader.Finish());
    }

    [Theory]
    [Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("""data: {"type":"error","error":{"type":"overloaded_error"}}""")]
    [InlineData("""data: {"type":"response.failed","response":{"usage":{"input_tokens":5,"output_tokens":1}}}""")]
    public void StreamWithoutSuccessfulEnd_RequiresEstimate(string last)
    {
        var reader = new ProxyUsage(events: true);
        reader.Feed("""data: {"type":"message_start","message":{"model":"claude-sonnet-4","usage":{"input_tokens":5,"output_tokens":1}}}"""u8);
        reader.Feed(Encoding.UTF8.GetBytes("\n\n" + last));
        Assert.Null(reader.Finish());
    }

    [Theory]
    [Trait("Lane", "unit")]
    [InlineData("message_stop")]
    [InlineData("response.completed")]
    [InlineData("response.incomplete")]
    public void StreamWithSuccessfulEnd_IsMeasured(string last)
    {
        var reader = new ProxyUsage(events: true);
        reader.Feed("""data: {"model":"gpt-5","usage":{"input_tokens":5,"output_tokens":1}}"""u8);
        reader.Feed(Encoding.UTF8.GetBytes($$"""{{"\n\n"}}data: {"type":"{{last}}"}"""));
        Assert.NotNull(reader.Finish());
    }

    [Fact]
    [Trait("Lane", "unit")]
    public void ExplicitZeroCounts_AcrossEvents_AreUsable()
    {
        var reader = new ProxyUsage(events: true);
        reader.Feed("""data: {"model":"gpt-5","usage":{"input_tokens":0}}"""u8);
        reader.Feed("\ndata: {\"usage\":{\"output_tokens\":0}}\ndata: {\"type\":\"message_stop\"}"u8);
        Assert.NotNull(reader.Finish());
    }
}
