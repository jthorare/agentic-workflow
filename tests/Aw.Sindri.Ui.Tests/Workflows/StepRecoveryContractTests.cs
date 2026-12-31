using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The app reads the 'recovery' of a node run and of a card's run (teams seam 4), and reads an answer from a Sindri without the field.</summary>
[Lane(TestLane.Unit)]
public sealed class StepRecoveryContractTests
{
    private const string Node = """{"node":"agent","itemIndex":0,"status":"running","input":null,"output":null,"truncated":false,"error":null""";

    private const string Run = "{\"runId\":\"a@1:1\",\"workflow\":\"a\",\"status\":\"running\"";

    private const string Recovery =
        ",\"recovery\":{\"state\":\"needs-check\",\"try\":1,\"tries\":2,\"conversation\":\"new\",\"since\":\"2026-01-02T03:04:05.0000000Z\",\"nextAt\":\"2026-01-02T03:05:00.0000000Z\","
        + "\"reason\":\"lost\",\"check\":{\"what\":\"push\",\"found\":\"nothing\",\"question\":\"Did it happen?\"}}";

    private static readonly StepRecoveryView _expected = new(
        "needs-check", 1, 2, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), "lost", "new", new DateTimeOffset(2026, 1, 2, 3, 5, 0, TimeSpan.Zero),
        new StepRecoveryCheckView("push", "nothing", "Did it happen?"));

    private static T Read<T>(string json)
        where T : class
    {
        var read = AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(json), SindriApiClient.Json);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : string.Empty);
        return read.Value;
    }

    [Fact]
    public void A_node_run_and_a_card_run_read_their_recovery()
    {
        Assert.Equal(_expected, Read<NodeRunView>(Node + Recovery + "}").Recovery);
        Assert.Equal(_expected, Read<BoardCardRunSummaryView>(Run + Recovery + "}").Recovery);
    }

    [Fact]
    public void An_answer_from_a_Sindri_without_the_field_reads_as_no_recovery()
    {
        Assert.Null(Read<NodeRunView>(Node + "}").Recovery);
        Assert.Null(Read<BoardCardRunSummaryView>(Run + "}").Recovery);
    }
}
