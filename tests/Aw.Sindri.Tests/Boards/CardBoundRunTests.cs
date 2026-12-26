using System.Text.Json.Nodes;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which card a run is bound to (boards spec REQ-9): the 'cardId' of its trigger's payload, as the board templates read it, else the card it inherited from the run that called it or whose agent session started it.</summary>
public sealed class CardBoundRunTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_trigger_names_the_card_of_its_payload() =>
        Assert.Equal(BoardCardId.From("crd_0123"), CardBoundRun.CardOf("""{"kind":"manual","payload":{"cardId":"crd_0123","version":4},"by":"owner"}"""));

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"kind":"workflow_call","payload":null,"parentRun":"nightly@1:1","cardId":"crd_0123"}""", "crd_0123")]
    [InlineData("""{"kind":"workflow_call","payload":{"repo":"api"},"parentRun":"nightly@1:1","cardId":"crd_0123"}""", "crd_0123")]
    [InlineData("""{"kind":"workflow_call","payload":{"cardId":"crd_4567"},"parentRun":"nightly@1:1","cardId":"crd_0123"}""", "crd_4567")]
    [InlineData("""{"kind":"workflow_call","payload":{"cardId":7},"parentRun":"nightly@1:1","cardId":"crd_0123"}""", "crd_0123")]
    [InlineData("""{"kind":"rerun","payload":null,"parentRun":"nightly@1:1","cardId":"crd_0123","of":"triage@1:100000001"}""", "crd_0123")]
    [InlineData("""{"kind":"manual","payload":null,"by":"session:s1","launchCard":"crd_0123"}""", "crd_0123")]
    [InlineData("""{"kind":"manual","payload":{"cardId":"crd_4567"},"by":"session:s1","launchCard":"crd_0123"}""", "crd_0123")]
    [InlineData("""{"kind":"rerun","payload":null,"launchCard":"crd_0123","of":"triage@1:1"}""", "crd_0123")]
    public void A_run_is_bound_to_its_payloads_card_else_to_the_one_it_inherited(string trigger, string card) =>
        Assert.Equal(BoardCardId.From(card), CardBoundRun.CardOf(trigger));

    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""["cardId"]""")]
    [InlineData("""{"kind":"manual"}""")]
    [InlineData("""{"kind":"manual","payload":null}""")]
    [InlineData("""{"kind":"manual","payload":{"repo":"api"}}""")]
    [InlineData("""{"kind":"manual","payload":{"cardId":7}}""")]
    [InlineData("""{"kind":"manual","payload":{"cardId":"not a card id"}}""")]
    [InlineData("""{"kind":"manual","cardId":"crd_0123"}""")]
    [InlineData("""{"kind":"workflow_call","payload":null,"parentRun":"nightly@1:1"}""")]
    [InlineData("""{"kind":"manual","payload":{"launchCard":"crd_0123"}}""")]
    public void A_trigger_with_no_card_of_its_own_or_its_callers_names_none(string? trigger) =>
        Assert.Null(CardBoundRun.CardOf(trigger));

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"kind":"workflow_call","payload":null,"parentRun":"nightly@1:1"}""", "crd_0123")]
    [InlineData("""{"kind":"workflow_call","payload":{"cardId":"crd_0123"},"parentRun":"nightly@1:1"}""", "crd_0123")]
    [InlineData("""{"kind":"workflow_call","payload":{"cardId":"crd_4567"},"parentRun":"nightly@1:1"}""", null)]
    [InlineData("""{"kind":"rerun","payload":{"cardId":"crd_4567"},"boardCard":"crd_4567","parentRun":"nightly@1:1"}""", null)]
    public void A_called_run_sees_the_callers_files_only_when_it_counts_for_the_callers_card(string trigger, string? files)
    {
        var parsed = (JsonObject)JsonNode.Parse(trigger)!;

        CardBoundRun.Inherit(parsed, Run("""{"kind":"board","payload":{"cardId":"crd_0123"},"boardCard":"crd_0123"}"""));

        Assert.Equal(files is null ? null : BoardCardId.From(files), AttachmentCard.Of(parsed.ToJsonString(), beganTrigger: null));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"kind":"manual","payload":{"cardId":"crd_0123"}}""")]
    [InlineData("""{"kind":"workflow_call","payload":{"cardId":"crd_0123","boardCard":"crd_0123"},"parentRun":"nightly@1:1","cardId":"crd_0123"}""")]
    public void A_payload_that_names_a_card_opens_no_files(string trigger)
    {
        var child = new JsonObject { ["kind"] = "workflow_call", ["parentRun"] = "nightly@1:1", ["payload"] = new JsonObject { ["cardId"] = "crd_0123" } };

        CardBoundRun.Inherit(child, Run(trigger));

        Assert.Null(AttachmentCard.Of(trigger, child.ToJsonString()));
    }

    private static WorkflowRun Run(string trigger) =>
        new(WorkflowRunId.From("nightly@1:1"), WorkflowId.From("WF-" + new string('0', 32)), Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, DateTimeOffset.UnixEpoch, EndedAt: null);
}
