using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_provider_handover_chain_reports_even_after_a_failed_hop_and_late_events_on_the_old_launch()
    {
        var (rig, card) = await Sent(_two);
        var failedHop = LaunchId.From("LCH-00000000000000000000000000000002");
        var switched = LaunchId.From("LCH-00000000000000000000000000000003");
        var t0 = KnownInstants.Epoch;
        var launches = new ConversationViews(
            ConversationViews.Ran(_agent, sequence: 99) with { RequestedAt = t0 },
            ConversationViews.Ran(failedHop, sequence: 2) with { Target = AgentId.From("codex"), State = LaunchState.Failed, TakesOverFrom = _agent, RequestedAt = t0.AddMinutes(1), SessionId = SessionId.From("11111111-2222-3333-4444-555555555555") },
            ConversationViews.Ran(switched, sequence: 3) with { Target = AgentId.From("antigravity"), TakesOverFrom = failedHop, RequestedAt = t0.AddMinutes(2), SessionId = SessionId.From("22222222-3333-4444-5555-666666666666") });
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));

        var old = await Reports(rig, wakes, _agent, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));
        var failed = await Reports(rig, wakes, failedHop, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));
        var done = await Reports(rig, wakes, switched, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await rig.CatchUp();

        Assert.True(old.IsError);
        Assert.True(failed.IsError);
        Assert.Equal("1 of 2: rootCause - done", done.Value.Line);
        Assert.Equal("2 of 2: review", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unrelated_session_linked_to_the_card_cannot_report_for_the_column_skill_or_lock_out_its_agent()
    {
        var (rig, card) = await Sent(_two);
        var linked = LaunchId.From("LCH-00000000000000000000000000000009");
        _ = (await rig.Cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Session, CardSessionLinks.RefOf("antigravity", linked)), Token)).Value;
        await rig.CatchUp();
        var t0 = KnownInstants.Epoch;
        var launches = new ConversationViews(
            ConversationViews.Ran(_agent, sequence: 1) with { RequestedAt = t0 },
            ConversationViews.Ran(linked, sequence: 2) with { Target = AgentId.From("antigravity"), RequestedAt = t0.AddMinutes(5), SessionId = SessionId.From("33333333-4444-5555-6666-777777777777") });
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));

        var intruder = await Reports(rig, wakes, linked, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        var owner = await Reports(rig, wakes, _agent, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await rig.CatchUp();

        Assert.True(intruder.IsError);
        Assert.Equal("1 of 2: rootCause - done", owner.Value.Line);
        Assert.Equal("2 of 2: review", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void Launches_projection_keeps_TakesOverFrom_on_the_folded_row()
    {
        var h = new SliceHarness();
        var handover = LaunchId.From("LCH-00000000000000000000000000000004");
        var request = new ItemOpenRequested(handover, A.FirstItemId, LaunchMode.Open, AgentId.From("antigravity"), "default") { TakesOverFrom = _agent };
        var entry = h.Events.Entry(EventTypes.ItemOpenRequested, request, "item.open-requested:test");
        var recorded = new LedgerEvent(Sequence: 7, Epoch: 1, entry.Envelope, entry.IdempotencyKey, entry.Item);

        var row = LaunchesProjection.Fold(request, repo: null, recorded);

        Assert.Equal(_agent, row.TakesOverFrom);
    }
}
