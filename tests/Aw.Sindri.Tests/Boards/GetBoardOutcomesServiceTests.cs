using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A board's outcomes: every card, finished ones too, and the state its proof is in now.</summary>
[Lane(TestLane.Integration)]
public sealed class GetBoardOutcomesServiceTests
{
    private static readonly string _head = new('a', 40);

    private readonly FakeReviewFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_card_shows_with_the_state_of_its_proof_and_a_removed_one_does_not()
    {
        var h = await BoardCardsHarness.Start();
        await Card(h, 1, proof: true);
        await Card(h, 2, proof: true, look: true);
        await Card(h, 3, proof: true);
        await Card(h, 4, proof: false);
        await Card(h, 5, proof: true);
        await h.Record(EventTypes.BoardCardMerged, new BoardCardMerged(Id(5), Pr(5), _head, MergeAllowance.Press, "human:cli", DateTimeOffset.UnixEpoch, WithoutReview: false), "merged");
        await h.Rebuild();
        _ = _facts.With(new ReviewFactsSnapshot([Pull(3, new string('b', 40)), Pull(5, new string('c', 40))], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

        var read = await Read(h);

        var states = read.Outcomes.ToDictionary(static o => o.Card.Value, static o => o.Status, StringComparer.Ordinal);
        Assert.Equal(
            [BoardProofStatus.Proven, BoardProofStatus.SubjectivePending, BoardProofStatus.Stale, BoardProofStatus.Unproven, BoardProofStatus.Proven],
            Enumerable.Range(1, 5).Select(n => states[Id(n).Value]));
        Assert.Equal((2, 1, 1, 1), (read.ProvenCount, read.UnprovenCount, read.StaleCount, read.SubjectivePendingCount));
    }

    [Fact]
    public async Task An_exemption_holds_only_while_the_pull_request_stays_at_the_exempted_commit()
    {
        var h = await BoardCardsHarness.Start();
        foreach (var n in (int[])[1, 2])
        {
            await Card(h, n, proof: false);
            await h.Record(EventTypes.BoardCardProofPolicySet,
                new BoardCardProofPolicySet(Id(n), ProofPolicyMode.Exempt, PreviousMode: null, "Only docs changed", _head, "human:cli"), "exempt:" + Id(n).Value);
        }

        await h.Rebuild();
        _ = _facts.With(new ReviewFactsSnapshot([Pull(1, _head), Pull(2, new string('b', 40))], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

        var read = await Read(h);

        Assert.Equal((1, 1, 0), (read.ExemptCount, read.UnprovenCount, read.ProvenCount));
        Assert.Equal(BoardProofStatus.Exempt, read.Outcomes.Single(static o => o.Card == Id(1)).Status);
    }

    [Fact]
    public async Task Five_hundred_cards_are_all_returned_within_the_budget()
    {
        var h = await BoardCardsHarness.Start();
        for (var n = 1; n <= 500; n++)
        {
            await Card(h, n, proof: n % 2 == 0);
        }

        await h.Rebuild();
        _ = await Read(h);
        var times = new List<double>();
        for (var n = 0; n < 20; n++)
        {
            var began = Stopwatch.GetTimestamp();
            Assert.Equal(500, (await Read(h)).Outcomes.Count);
            times.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
        }

        times.Sort();
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"p95 of 20 reads of 500 cards: {times[18]:F1} ms"));
        Assert.True(times[18] < 250, string.Create(CultureInfo.InvariantCulture, $"p95 is {times[18]:F1} ms"));
    }

    private async Task<GetBoardOutcomesResponse> Read(BoardCardsHarness h) =>
        (await new GetBoardOutcomesService(h.Boards.Views.Views, _facts, h.Progress()).Handle(new GetBoardOutcomesRequest(BoardCardsHarness.Work.Value), Token)).Value;

    private static BoardCardId Id(int n) => BoardCardId.From(string.Create(CultureInfo.InvariantCulture, $"crd-{n}"));

    private static string Pr(int n) => string.Create(CultureInfo.InvariantCulture, $"acme/web#{n}");

    private static ReviewPull Pull(int n, string head) => new("acme/web", n, "t", "a", Draft: false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, head, [], [], ReviewersRead: true, []);

    private static async Task Card(BoardCardsHarness h, int n, bool proof, bool look = false)
    {
        var id = Id(n);
        await h.Record(EventTypes.BoardCardAdded, new BoardCardAdded(id, BoardCardsHarness.Work, "Build", "Card", IssueKey: null, Pr(n)), "add:" + id.Value);
        if (proof)
        {
            await h.Record(EventTypes.BoardCardProofRecorded, new BoardCardProofRecorded(id, BoardCardsHarness.Work, ProofKind.VerificationPack, _head, "sha256:1", ProofVerdict.Fixed,
                new ProofOutcome("Size", "KB", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective), 1, 1, HasPictures: false, "pack.json", "sindri:run-1", look, SubjectiveApprovedBy: null, SubjectiveApprovedAt: null, "service:workflow"), "proof:" + id.Value);
        }
    }
}
