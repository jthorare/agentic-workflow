using Aw.Sindri.Core;
using Aw.Sindri.Core.Evolve;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>The release and conditional-stage rules every <see cref="IProposalStore"/> honours, run against the fake and the SQLite store.</summary>
public abstract class ProposalStoreContract
{
    private const string Actor = "human:cli";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The store under test, on an empty ledger.</summary>
    /// <returns>The store.</returns>
    protected abstract IProposalStore Create();

    /// <summary>Moves the clock the store stamps rows with.</summary>
    /// <param name="by">How far.</param>
    protected abstract void Advance(TimeSpan by);

    [Fact]
    public async Task Release_puts_a_parked_proposal_back_as_proposed_with_the_actor_and_time()
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        _ = await store.Hold("skill:review", "Run the tests", Token);
        Advance(TimeSpan.FromMinutes(5));

        var released = (await store.Release(id, Actor, Token)).Value;
        var stored = (await store.Find(id, Token)).Value!;

        Expect.Equal(Shape(released), Shape(stored));
        Expect.Equal((ProposalState.Proposed, 0, null, Actor), (stored.State, stored.Attempts, stored.HeldBy, stored.ReleasedBy));
        Expect.Equal(stored.UpdatedAt, stored.ReleasedAt);
        Expect.True(stored.ReleasedAt > stored.CreatedAt);
        Expect.True(ProposalStates.CanStage(stored.State, stored.Attempts));
    }

    [Theory]
    [InlineData("proposed")]
    [InlineData("staged")]
    [InlineData("rejected")]
    public async Task Release_of_a_proposal_that_is_not_held_is_not_releasable(string state)
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        if (state == "staged")
        {
            var read = (await store.Find(id, Token)).Value!;
            _ = await store.Stage(id, read, ProposalStates.After(LeakVerdict.Clean, read.Attempts), heldBy: null, Token);
        }
        else if (state == "rejected")
        {
            _ = await store.Reject(id, Token);
        }

        var answer = await store.Release(id, Actor, Token);

        Expect.Equal(SindriErrors.ProposalNotReleasable.Code, answer.Error.Code);
        Expect.True((await store.Find(id, Token)).Value!.ReleasedBy is null);
    }

    [Fact]
    public async Task Release_of_an_unknown_id_is_not_found()
    {
        var answer = await Create().Release(ProposalId.From("prp_" + new string('0', 32)), Actor, Token);

        Expect.Equal(SindriErrors.ProposalNotFound.Code, answer.Error.Code);
    }

    [Fact]
    public async Task A_clean_stage_from_proposed_applies_as_staged_with_one_attempt()
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        var read = (await store.Find(id, Token)).Value!;

        var answer = (await store.Stage(id, read, new StageOutcome(ProposalState.Staged, 1), heldBy: null, Token)).Value;

        Expect.True(answer.Applied);
        Expect.Equal((ProposalState.Staged, 1), (answer.Current.State, answer.Current.Attempts));
        Expect.Equal(Shape(answer.Current), Shape((await store.Find(id, Token)).Value!));
    }

    [Fact]
    public async Task A_held_stage_records_the_layer_that_held_it()
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        var read = (await store.Find(id, Token)).Value!;

        var answer = (await store.Stage(id, read, new StageOutcome(ProposalState.Held, 1), LeakLayer.Judge, Token)).Value;

        Expect.True(answer.Applied);
        Expect.Equal((ProposalState.Held, 1, (LeakLayer?)LeakLayer.Judge), (answer.Current.State, answer.Current.Attempts, answer.Current.HeldBy));
    }

    [Fact]
    public async Task A_hold_between_the_read_and_the_write_wins()
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        var read = (await store.Find(id, Token)).Value!;
        Advance(TimeSpan.FromSeconds(1));
        _ = await store.Hold("skill:review", "Run the tests", Token);

        var answer = (await store.Stage(id, read, new StageOutcome(ProposalState.Staged, 1), heldBy: null, Token)).Value;

        Expect.True(!answer.Applied);
        Expect.Equal((ProposalState.Held, 3), (answer.Current.State, answer.Current.Attempts));
        Expect.Equal(Shape(answer.Current), Shape((await store.Find(id, Token)).Value!));
    }

    [Fact]
    public async Task A_reject_between_the_read_and_the_write_wins()
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        var read = (await store.Find(id, Token)).Value!;
        Advance(TimeSpan.FromSeconds(1));
        _ = await store.Reject(id, Token);

        var answer = (await store.Stage(id, read, new StageOutcome(ProposalState.Staged, 1), heldBy: null, Token)).Value;

        Expect.True(!answer.Applied);
        Expect.Equal(ProposalState.Rejected, answer.Current.State);
        Expect.Equal(ProposalState.Rejected, (await store.Find(id, Token)).Value!.State);
    }

    [Fact]
    public async Task A_proposal_the_gate_may_not_stage_is_refused_and_unknown_is_not_found()
    {
        var store = Create();
        var id = await Seed(store, "Run the tests");
        _ = await store.Hold("skill:review", "Run the tests", Token);
        var parked = (await store.Find(id, Token)).Value!;

        var refused = await store.Stage(id, parked, new StageOutcome(ProposalState.Staged, 4), heldBy: null, Token);
        var missing = await store.Stage(ProposalId.From("prp_" + new string('0', 32)), parked with { State = ProposalState.Proposed, Attempts = 0 }, new StageOutcome(ProposalState.Staged, 1), heldBy: null, Token);

        Expect.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Expect.Equal(SindriErrors.ProposalNotFound.Code, missing.Error.Code);
        Expect.Equal(ProposalState.Held, (await store.Find(id, Token)).Value!.State);
    }

    // why: a stored proposal holds a list, so two reads of the same row are not equal as records
    private static (ProposalState, int, LeakLayer?, DateTimeOffset, string?, DateTimeOffset?) Shape(StoredProposal p) =>
        (p.State, p.Attempts, p.HeldBy, p.UpdatedAt, p.ReleasedBy, p.ReleasedAt);

    private static async Task<ProposalId> Seed(IProposalStore store, string title)
    {
        var original = new Proposal(ProposalKind.SkillEdit, "skill:review", title, "The human corrected this twice.", new ProposalChange(["skills/review/SKILL.md"], "Add a step."), ["transcript:1a2b3c4d#12"]);
        return (await store.Save(new ProposalToSave(original, ProposalTier.Code, [new LeakSource("transcript:1a2b3c4d", ["No, run the tests first."])], "test"), Token)).Value.Id;
    }
}
