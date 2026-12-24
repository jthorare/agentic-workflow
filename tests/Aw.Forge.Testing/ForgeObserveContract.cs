using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Xunit;

namespace Aw.Forge.Testing;

/// <summary>
/// The strict observation on a seeded forge (issue 5222, PR 1): a world pull request is never a complete reading by default,
/// a seeded one is, and a move between the two target reads makes it stale without a write. Runs against the fake and the
/// file forge through <see cref="ForgeContract"/>.
/// </summary>
public abstract class ForgeObserveContract : ForgeReadContract
{
    /// <summary>An unseeded pull request reads with its threads but is incomplete: no policy, merge base or repository id.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_unseeded_pull_request_is_never_a_complete_observation()
    {
        var (run, pull) = await OpenForObserve();
        _ = Expect.Ok(run.Seed!.SeedThread(new SeedThreadRequest(pull, CommentKind.Thread, "reviewer", "MEMBER", IsBot: false, Path: "src/a.cs", Body: "fix", CreatedAt: At)), "SeedThread");

        var observation = Expect.Ok(await run.Forge.Observe(pull, Ct), "Observe");

        Expect.That(!observation.Complete, "incomplete by default");
        Expect.That(observation.Gaps.Any(g => g.Kind == ObservationGapKind.Unsupported && g.Source == "policy"), "the policy is unsupported");
        Expect.That(!observation.Required.Known, "the policy is unknown, not empty");
        Expect.That(observation.Threads.Count == 1 && !observation.Threads[0].Resolved, "the thread is read");
    }

    /// <summary>A seeded pull request is a complete reading with the seeded target and policy.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_seeded_pull_request_is_a_complete_observation()
    {
        var (run, pull) = await OpenForObserve();
        _ = Expect.Ok(run.Seed!.SeedObservation(new SeedObservationRequest(pull, RepoId: 4242, MergeBase: Sha('c'), Required: [new RequiredContext("build", AppId: null, "protection")])), "SeedObservation");

        var observation = Expect.Ok(await run.Forge.Observe(pull, Ct), "Observe");

        Expect.That(observation.Complete, "complete: " + string.Join("; ", observation.Gaps));
        Expect.That(observation.Target.RepoId == 4242 && observation.Target.MergeBase == Sha('c') && observation.Target.Head == Sha('a'), "the seeded target");
        Expect.That(observation.Required.Known && observation.Required.Contexts.Single().Context == "build", "the seeded policy");
        Expect.That(observation.Digest.Length == 64, "a sha256 digest");
    }

    /// <summary>A head that moves mid-reading makes the observation stale, and the observation itself writes nothing.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_head_that_moves_mid_reading_is_stale()
    {
        var (run, pull) = await OpenForObserve();
        _ = Expect.Ok(run.Seed!.SeedObservation(new SeedObservationRequest(pull, 4242, Sha('c'), Required: [], MoveHeadTo: Sha('d'))), "SeedObservation");
        var threadsBefore = Expect.Ok(await run.Forge.ListThreads(pull, Ct), "ListThreads").Count;

        var moved = Expect.Ok(await run.Forge.Observe(pull, Ct), "Observe");
        var again = Expect.Ok(await run.Forge.Observe(pull, Ct), "Observe again");

        Expect.That(moved.Gaps.Any(g => g.Kind == ObservationGapKind.TargetMoved && g.Detail.Contains(Sha('d'), StringComparison.Ordinal)), "stale, naming the new head");
        Expect.That(moved.Target.Head == Sha('a'), "pinned to the head it started on");
        Expect.That(again.Complete && again.Target.Head == Sha('d'), "the move happens once; the next reading is complete on the new head");
        Expect.That(Expect.Ok(await run.Forge.ListThreads(pull, Ct), "ListThreads").Count == threadsBefore, "no thread, reply or review was written");
    }

    /// <summary>A base tip that moves mid-reading makes the observation stale.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_base_that_moves_mid_reading_is_stale()
    {
        var (run, pull) = await OpenForObserve();
        _ = Expect.Ok(run.Seed!.SeedObservation(new SeedObservationRequest(pull, 4242, Sha('c'), Required: [], MoveBaseTo: Sha('e'))), "SeedObservation");

        var moved = Expect.Ok(await run.Forge.Observe(pull, Ct), "Observe");

        Expect.That(moved.Gaps.Any(g => g.Kind == ObservationGapKind.TargetMoved && g.Detail.Contains(Sha('e'), StringComparison.Ordinal)), "stale, naming the new base tip");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset At { get; } = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private async Task<(ForgeUnderTest Run, ForgeRef Pull)> OpenForObserve()
    {
        var run = Create();
        var pull = Expect.Ok(await run.Forge.OpenPull(new OpenPullRequest(run.Repo, "feature/observe", "main", Sha('a'), "Title", "Body", Draft: true), Ct), "OpenPull");
        return (run, pull);
    }
}
