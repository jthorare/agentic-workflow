using Aw.Kernel.Json;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Infrastructure.Reviews.Readiness;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>The decision record's generation (issue 5222, PR 14): a line written before it existed still reads, as null.</summary>
public sealed class ReadinessDecisionGenerationJsonTests
{
    private static readonly System.Text.Json.JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);

    [Fact, Trait("Lane", "unit")]
    public void A_record_line_from_before_the_generation_reads_as_null()
    {
        var decision = new ReadinessDecision("in-1", 4242, 7, "b", "c", "a", "d", 1, Ready: false, [], "obs-1", BotVerdict: null, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var line = System.Text.Encoding.UTF8.GetString(AwJson.Serialize(decision, _json)).Replace(",\"generation\":null", string.Empty, StringComparison.Ordinal);

        var read = AwJson.Deserialize<ReadinessDecision>(System.Text.Encoding.UTF8.GetBytes(line), _json);

        Assert.DoesNotContain("generation", line, StringComparison.Ordinal);
        Assert.Null(read.Value.Generation);
        Assert.Equal("in-1", read.Value.InputDigest);
    }
}
