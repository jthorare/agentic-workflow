using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The golden of 'GET /sindri/boards/{board}/outcomes': one card that the board's command proved and one without a proof.</summary>
internal static class BoardOutcomesScenarios
{
    internal const string Slug = "boards-id-outcomes";
    internal const string Listed = "listed";

    private static readonly BoardId _board = BoardId.From("brd-golden");
    private static readonly BoardCardId _proven = BoardCardId.From("crd-proven");

    public static async Task<string> Answer(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", DefaultBoard.Columns, Repo: null), "board.created:" + _board.Value, ct);
        foreach (var card in new[] { _proven, BoardCardId.From("crd-unproven") })
        {
            await ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "In Progress", "Card " + card.Value, IssueKey: null, PrimaryPr: null), "board.card.added:" + card.Value, ct);
        }

        var outcome = new ProofOutcome("Smaller page", "KB", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective);
        await ViewScenarios.Append(host, EventTypes.BoardCardProofRecorded, new BoardCardProofRecorded(_proven, _board, ProofKind.VerificationPack, new string('a', 40), "sha256:1", ProofVerdict.Fixed,
            outcome, 1, 1, HasPictures: false, "pack.json", "sindri:run-1", NeedsSubjectiveSignoff: false, SubjectiveApprovedBy: null, SubjectiveApprovedAt: null, "service:workflow"), "board.card.proof.recorded:golden", ct);
        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Get($"/sindri/boards/{_board.Value}/outcomes", ItemScenarios.Human(host)))).Body;
    }
}
