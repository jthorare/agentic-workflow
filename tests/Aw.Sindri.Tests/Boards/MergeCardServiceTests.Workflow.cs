using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

// 'board_card_merge': what a workflow needs before it merges.
public sealed partial class MergeCardServiceTests
{
    private const string BoardRun = "sindri:run-1";

    private static readonly NodeId _approve = NodeId.From("approve_merge");

    [Fact]
    public async Task A_proven_and_reviewed_card_merges_by_itself_when_the_board_allows_it()
    {
        var card = await Card(Green(1));
        await Allow(card);
        await Prove(card);

        var merged = (await Merge(card, await TurnedOn("human:cli"))).Value;

        Assert.Equal((true, "service:workflow"), (merged.Merged, merged.By));
        Assert.Equal(Head, Assert.Single(_forge.Merges).ExpectedHead);
        var recorded = Assert.Single(_rig.H.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardMerged);
        Assert.Equal(MergeAllowance.WorkflowProven, _rig.H.Boards.Slice.Events.Payload<BoardCardMerged>(recorded).Value.How);
        await _rig.H.Boards.CatchUp();
        Assert.True((await _rig.Row(card)).ProofSummary!.TerminalProven);
    }

    [Theory]
    [InlineData("board says no")]
    [InlineData("no proof")]
    [InlineData("older proof")]
    [InlineData("agent's own check")]
    [InlineData("handed in by the owner")]
    [InlineData("needs a look")]
    public async Task Without_a_question_a_gap_in_the_proof_or_the_permission_holds_the_merge(string gap)
    {
        var card = await Card(Green(1));
        if (gap != "board says no")
        {
            await Allow(card);
        }

        if (gap != "no proof")
        {
            await Prove(card,
                head: gap == "older proof" ? Pushed : Head,
                source: gap switch { "agent's own check" => "sindri:fix-check", "handed in by the owner" => "sindri:owner-1", _ => BoardRun },
                look: gap == "needs a look");
        }

        var held = (await Merge(card, await TurnedOn("human:cli"))).Value;

        Assert.False(held.Merged);
        Assert.NotEmpty(held.Reason);
        Assert.Empty(_forge.Merges);
    }

    [Fact]
    public async Task The_owners_answer_merges_a_card_that_needs_a_look_on_a_board_that_never_merges_by_itself()
    {
        var card = await Card(Green(1));
        await Prove(card, look: true);
        var run = await TurnedOn("human:ui");
        await Answer(run, "merge", "human:ui");

        var merged = (await Merge(card, run, _approve)).Value;

        Assert.Equal((true, "human:ui"), (merged.Merged, merged.By));
        _ = Assert.Single(_forge.Merges);
    }

    [Theory]
    [InlineData("merge", "session:mcp")]
    [InlineData("merge", "human:mate")]
    [InlineData("merge", "service:triage")]
    [InlineData("hold", "human:cli")]
    public async Task An_answer_that_is_not_the_owners_yes_merges_nothing(string answer, string by)
    {
        var card = await Card(Green(1));
        await Allow(card);
        await Prove(card);
        var run = await TurnedOn("human:cli");
        await Answer(run, answer, by);

        var held = (await Merge(card, run, _approve)).Value;

        Assert.False(held.Merged);
        Assert.Empty(_forge.Merges);
    }

    [Fact]
    public async Task The_owners_answer_does_not_merge_what_an_agents_own_check_proved()
    {
        var card = await Card(Green(1));
        await Prove(card, source: "sindri:fix-check");
        var run = await TurnedOn("human:cli");
        await Answer(run, "merge", "human:cli");

        Assert.False((await Merge(card, run, _approve)).Value.Merged);
        Assert.Empty(_forge.Merges);
    }

    [Fact]
    public async Task The_answer_to_an_agents_own_question_approves_no_merge()
    {
        var card = await Card(Green(1));
        await Prove(card);
        var run = await TurnedOn("human:cli");
        var agent = NodeId.From("agent");
        await _rig.H.Record(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(run, agent, "merge", "human:cli"), $"workflow.answered:{run.Value}:{agent.Value}");

        Assert.False((await Merge(card, run, agent)).Value.Merged);
        Assert.Empty(_forge.Merges);
    }

    [Fact]
    public async Task A_proven_head_that_was_pointed_at_another_branch_is_held()
    {
        var pull = Green(1);
        var card = await Card(pull);
        await Allow(card);
        await Prove(card);
        pull.Base = "release";

        var held = (await Merge(card, await TurnedOn("human:cli"))).Value;

        Assert.False(held.Merged);
        Assert.Contains("'release'", held.Reason, StringComparison.Ordinal);
        Assert.Empty(_forge.Merges);
    }

    [Theory]
    [InlineData("session:mcp", WorkflowRunMode.Live, 1)]
    [InlineData("human:mate", WorkflowRunMode.Live, 1)]
    [InlineData("human:cli", WorkflowRunMode.Test, 1)]
    [InlineData("human:cli", WorkflowRunMode.Live, 2)]
    [InlineData(null, WorkflowRunMode.Live, 1)]
    public async Task Only_a_live_run_of_the_revision_the_owner_turned_on_merges(string? by, string mode, int active)
    {
        var card = await Card(Green(1));
        await Allow(card);
        await Prove(card);

        var held = (await Merge(card, await TurnedOn(by, mode, active))).Value;

        Assert.False(held.Merged);
        Assert.Contains("board_card_merge", held.Reason, StringComparison.Ordinal);
        Assert.Empty(_forge.Merges);
    }

    [Fact]
    public async Task A_head_nobody_reviewed_is_held_until_an_owners_workflow_links_its_review()
    {
        var pull = Green(1);
        Reviewed(1, pull, "COMMENTED", Head);
        var card = await Card(pull);
        await Allow(card);
        await Prove(card);
        var run = await TurnedOn("human:cli");

        var before = (await Merge(card, run)).Value;
        using (_rig.H.Boards.Session())
        {
            _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Evidence, $"reviewed-sha:{Head}@forged"), Token)).Value;
        }

        await _rig.H.Boards.CatchUp();
        var forged = (await Merge(card, run)).Value;
        Assert.True((await Linker().Link(new BoardCardToLink(card, BoardCardLinkKind.Evidence, $"reviewed-sha:{Head}@run") { Run = run }, Token)).IsSuccess);
        await _rig.H.Boards.CatchUp();
        var after = (await Merge(card, run)).Value;

        Assert.Equal((false, false, true), (before.Merged, forged.Merged, after.Merged));
        Assert.Contains("review", before.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("proof-passed:abc@run", false)]
    [InlineData("  REVIEWED-SHA:abc@run", false)]
    [InlineData("https://ci.example/build/7", true)]
    public async Task A_session_made_workflow_links_plain_evidence_and_nothing_that_vouches_for_a_commit(string reference, bool links)
    {
        var card = await Card();
        var run = await TurnedOn("session:mcp");

        var linked = await Linker().Link(new BoardCardToLink(card, BoardCardLinkKind.Evidence, reference) { Run = run }, Token);

        Assert.Equal(links, linked.IsSuccess);
        Assert.Equal(links ? null : SindriErrors.AuthRefused.Code, linked.IsError ? linked.Error.Code : null);
    }

    private OwnerWorkflowAuthority Authority() => new(_rig.Runs, _rig.Workflows, _rig.H.Boards.Slice.Store, _rig.H.Boards.Slice.Events);

    private WorkflowBoardCardLinker Linker() => new(_rig.H.Cards(), _rig.H.Boards.Slice.Callers, _rig.Gate, Authority());

    private async Task<Kernel.Result<BoardCardMergedResult>> Merge(BoardCardId card, WorkflowRunId run, NodeId? approval = null)
    {
        var slice = _rig.H.Boards.Slice;
        var merges = new MergeCardService(slice.Callers, _rig.H.Cards(), _rig.Gate, _forge, new InMemoryProfiles(), slice.Clock, Look());
        var merger = new WorkflowBoardCardMerger(Authority(), new WorkflowMergeApproval(slice.Store, slice.Events, slice.Clock), _rig.H.Boards.Views.Views, slice.Callers, merges, slice.Clock);
        return await merger.Merge(new BoardCardToMerge(run, card, Head, approval, "merge"), Token);
    }

    private async Task Allow(BoardCardId card) =>
        await _rig.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated((await _rig.Row(card)).Board, AutoMergeProven: true), "test.allow");

    private async Task Prove(BoardCardId card, string head = Head, string source = BoardRun, bool look = false)
    {
        var kind = source == "sindri:fix-check" ? ProofKind.FixCheck : ProofKind.VerificationPack;
        await _rig.H.Record(EventTypes.BoardCardProofRecorded, new BoardCardProofRecorded(card, (await _rig.Row(card)).Board, kind, head, "sha256:1", ProofVerdict.Fixed,
            new ProofOutcome("Size", "KB", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective), 1, 1, HasPictures: false, "pack.json", source, look, SubjectiveApprovedBy: null, SubjectiveApprovedAt: null, "service:workflow"), "test.proof");
        await _rig.H.Boards.CatchUp();
    }

    private async Task<WorkflowRunId> TurnedOn(string? by, string mode = WorkflowRunMode.Live, int active = 1)
    {
        if (active == 2)
        {
            var spec = (await _rig.Workflows.GetRevision(CardGateRig.Workflow, 1, Token)).Value.Spec;
            _ = (await _rig.Workflows.Save(CardGateRig.Workflow, 1, spec with { Description = "two" }, "owner", Token)).Value;
        }

        _ = (await _rig.Workflows.Activate(CardGateRig.Workflow, active, Token)).Value;
        if (by is not null)
        {
            await _rig.H.Record(EventTypes.WorkflowActivated, new WorkflowChangedPayload(CardGateRig.Workflow, CardGateRig.Slug, active, SpecHash: null, by), "test.activated");
        }

        var run = new WorkflowRun(CardGateRig.Run(1), CardGateRig.Workflow, 1, "{}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _rig.H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null, mode);
        return (await _rig.Runs.Insert(run, Token)).Value.Id;
    }

    private Task Answer(WorkflowRunId run, string answer, string by) =>
        _rig.H.Record(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(run, _approve, answer, by), $"workflow.answered:{run.Value}:{_approve.Value}");
}
