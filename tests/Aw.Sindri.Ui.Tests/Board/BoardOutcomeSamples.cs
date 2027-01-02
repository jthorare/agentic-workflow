using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>What a board's cards proved, as GET /sindri/boards/{board}/outcomes answers it.</summary>
internal static class BoardOutcomeSamples
{
    internal static ProofOutcomeView Smaller { get; } = new("The page is smaller", "Page weight", "65.8", "9.4", "-86%", "pack.json", Unit: "KB");

    internal static BoardCardOutcomeView Proven(string card, string title = "Shrink the page", bool finished = false) =>
        new(card, title, "Done", finished, "proven", Outcome: Smaller, OutcomeCount: 1, Verdict: "fixed");

    internal static BoardCardOutcomeView Of(string card, string status, string? verdict) =>
        Proven(card) with { Status = status, Verdict = verdict, Outcome = verdict is null ? null : Smaller };

    internal static BoardOutcomesView Board(params BoardCardOutcomeView[] cards) =>
        new("brd_1", new BoardClosePolicyView(RequireSweeps: true), ProvenCount: cards.Count(static c => string.Equals(c.Status, "proven", StringComparison.Ordinal)), Outcomes: cards);

    internal static ComposedBoardView Done(params string[] cards) =>
        BoardSamples.Board([.. cards.Select(static c => BoardSamples.Card(c, "Done", "Card " + c))], [], leftBehind: 0, BoardSamples.Github);

    internal static CardProofView Pack(params ProofOutcomeView[] outcomes) =>
        new(Proof: BoardProofSamples.Proof("fixed") with { Pictures = [], Steps = [], Outcomes = outcomes }, Age: "current")
        {
            Status = "proven",
            Evidence = [new ProofEvidenceView("pack.json", "/proofs/run", "/proofs/run/pack.json"), new ProofEvidenceView("shots/after.png", "/proofs/run")],
        };
}
