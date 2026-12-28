using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ops;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Tests.Library;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.Graph;

/// <summary>The spec's optional 'maxRuns' (issue 6050): how many runs of a 'queue' workflow work at once; anything but a whole number above 0 is refused.</summary>
[Lane(TestLane.Unit)]
public sealed class GraphMaxRunsSpecTests
{
    private static GraphSpec Simple() => Spec([Trigger("daily"), Prompt("ask", "Say hi")], [Edge("daily", "ask")]);

    private static string Json(string maxRuns) =>
        """{"version":1,"name":"Limited","concurrency":"queue","nodes":[{"id":"start","type":"manual","config":{}}],"edges":[],"maxRuns":""" + maxRuns + "}";

    private static bool Refused(GraphSpec spec) =>
        Validator().Validate(spec, GraphMode.Draft).Findings.Any(static f => string.Equals(f.Code, "GRAPH-CONCURRENCY-001", StringComparison.Ordinal) && f.Severity == GraphSeverity.Error);

    [Fact]
    public void Max_runs_reads_and_writes_back()
    {
        var spec = GraphJson.Parse(Json("2")).Value;

        Assert.Equal(2, spec.MaxRuns);
        Assert.Contains("\"maxRuns\":2", GraphJson.Write(spec), StringComparison.Ordinal);
    }

    [Fact]
    public void A_spec_without_max_runs_writes_no_member()
    {
        Assert.Null(Simple().MaxRuns);
        Assert.DoesNotContain("maxRuns", GraphJson.Write(Simple()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"2\"")]
    [InlineData("1.5")]
    [InlineData("true")]
    [InlineData("{}")]
    public void Max_runs_that_is_not_a_whole_number_is_refused_by_name(string value)
    {
        var parsed = GraphJson.Parse(Json(value));

        Assert.True(parsed.IsError);
        Assert.Equal(SindriErrors.GraphInvalid.Code, parsed.Error.Code);
        Assert.Contains("maxRuns must be a whole number above 0", parsed.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Max_runs_of_zero_or_less_is_a_finding(int maxRuns) =>
        Assert.True(Refused(Simple() with { Concurrency = "queue", MaxRuns = maxRuns }));

    [Theory]
    [InlineData(null)]
    [InlineData("one-per-workflow")]
    [InlineData("unlimited")]
    public void Max_runs_without_queue_is_a_finding(string? concurrency) =>
        Assert.True(Refused(Simple() with { Concurrency = concurrency, MaxRuns = 2 }));

    [Fact]
    public void Max_runs_with_queue_passes() => Assert.False(Refused(Simple() with { Concurrency = "queue", MaxRuns = 2 }));

    [Fact]
    public void Set_meta_sets_max_runs_and_zero_clears_it()
    {
        var set = GraphOps.Apply(Simple(), 1, 1, [new SetMetaOp(Concurrency: "queue") { MaxRuns = 2 }], Validator()).Value;
        var kept = GraphOps.Apply(set, 1, 1, [new SetMetaOp(Name: "Renamed")], Validator()).Value;
        var cleared = GraphOps.Apply(kept, 1, 1, [new SetMetaOp { MaxRuns = 0 }], Validator()).Value;

        Assert.Equal(2, set.MaxRuns);
        Assert.Equal(2, kept.MaxRuns);
        Assert.Null(cleared.MaxRuns);
    }

    [Fact]
    public void The_conflict_limit_ops_file_queues_with_two_places()
    {
        var path = Path.Combine(LibraryValidateTests.RepoRoot(), "docs", "sindri", "workflows", "pr-event-filters", "event-pr-conflict-limit.ops.json");

        var result = GraphOps.Apply(Simple(), 1, 1, GraphOpJson.Parse(File.ReadAllText(path)).Value, Validator()).Value;

        Assert.Equal(("queue", 2), (result.Concurrency, result.MaxRuns.GetValueOrDefault()));
    }
}
