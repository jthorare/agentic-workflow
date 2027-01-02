using Aw.Sindri.Client;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Host;

namespace Aw.Sindri.Tests.GetWorkflowRun;

/// <summary>The 'recovery' field as Sindri writes it (teams seam 4): its names and words are what the other teams build on.</summary>
[Lane(TestLane.Unit)]
public sealed class StepRecoveryWireTests
{
    private static readonly JsonSerializerOptions _json = SindriJson.CreateOptions();

    private static NodeRunView Node(StepRecovery? recovery) =>
        new(NodeId.From("agent"), 0, "running", Input: null, Output: null, Truncated: false, Error: null) { Recovery = recovery };

    private static string Written(NodeRunView view) => Encoding.UTF8.GetString(AwJson.Serialize(view, _json));

    [Fact]
    public void A_node_run_without_a_recovery_has_no_recovery_field() =>
        Assert.DoesNotContain("recovery", Written(Node(recovery: null)), StringComparison.Ordinal);

    [Fact]
    public void A_recovery_is_written_with_the_names_and_words_of_the_seam()
    {
        var since = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var recovery = new StepRecovery(StepRecoveryState.NeedsCheck, 1, 2, Conversation: null, since, NextAt: null, "Sindri stopped while it pushed.",
            new StepRecoveryCheck("push", "the branch is not on the remote", "Did the push happen?"));

        Assert.EndsWith(
            "\"recovery\":{\"state\":\"needs-check\",\"try\":1,\"tries\":2,\"conversation\":null,\"since\":\"2026-01-02T03:04:05.0000000Z\",\"nextAt\":null,"
            + "\"reason\":\"Sindri stopped while it pushed.\",\"check\":{\"what\":\"push\",\"found\":\"the branch is not on the remote\",\"question\":\"Did the push happen?\"}}}",
            Written(Node(recovery)),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StepRecoveryState.Reconnecting, StepRecoveryConversation.Same, "reconnecting", "same")]
    [InlineData(StepRecoveryState.Continuing, StepRecoveryConversation.New, "continuing", "new")]
    [InlineData(StepRecoveryState.WaitingOwner, StepRecoveryConversation.Same, "waiting-owner", "same")]
    [InlineData(StepRecoveryState.Failed, StepRecoveryConversation.New, "failed", "new")]
    public void Each_state_and_conversation_has_its_word(StepRecoveryState state, StepRecoveryConversation conversation, string stateWord, string conversationWord)
    {
        var recovery = new StepRecovery(state, 0, 2, conversation, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "lost", Check: null);

        using var written = JsonDocument.Parse(Written(Node(recovery)));

        var field = written.RootElement.GetProperty("recovery");
        Assert.Equal((stateWord, conversationWord), (field.GetProperty("state").GetString(), field.GetProperty("conversation").GetString()));
    }
}
