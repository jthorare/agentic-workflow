using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Graph;

/// <summary>Workflows page spec §3.2: a run id's occurrence is ten digits wide (up to the int ceiling), so a test run counts from 1,000,000,000 above every live run's nine digits.</summary>
[Lane(TestLane.Unit)]
public sealed class TestRunIdBandTests
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("contract-drift");

    [Fact]
    public void A_ten_digit_occurrence_is_a_valid_run_id_and_reads_back()
    {
        var id = WorkflowRunId.Of(_slug, 3, 1_000_000_000);

        Assert.Equal("contract-drift@3:1000000000", id.Value);
        Assert.Equal(1_000_000_000, id.Occurrence);
        Assert.True(WorkflowRunId.TryFrom(id.Value, out var parsed));
        Assert.Equal(1_000_000_000, parsed.Occurrence);
    }

    [Fact]
    public void The_int_ceiling_is_the_last_valid_occurrence()
    {
        Assert.Equal(int.MaxValue, WorkflowRunId.Of(_slug, 1, int.MaxValue).Occurrence);
        Assert.False(WorkflowRunId.TryFrom("contract-drift@1:2147483648", out _));
        Assert.False(WorkflowRunId.TryFrom("contract-drift@1:9999999999", out _));
        Assert.False(WorkflowRunId.TryFrom("contract-drift@1:10000000000", out _));
    }

    [Fact]
    public void A_needs_you_row_id_takes_a_ten_digit_run_occurrence()
    {
        Assert.True(NeedsYouRowId.TryParse("run-failed:contract-drift@3:1000000000", provider: null, out _));
        Assert.True(NeedsYouRowId.TryParse("workflow-notify:contract-drift@3:1000000000:notify", provider: null, out _));
        Assert.True(NeedsYouRowId.TryParse("question:contract-drift@3:1000000000:ask", provider: null, out _));
    }
}
