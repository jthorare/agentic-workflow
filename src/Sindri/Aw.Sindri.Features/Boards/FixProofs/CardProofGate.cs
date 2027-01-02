using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>What 'proof_evaluate' reads: the proof on the card's own row, after a run of the board's command when the step asks for one.</summary>
/// <param name="runner">Runs the board's command.</param>
/// <param name="targets">The live head, when the step names none.</param>
/// <param name="callers">The run acts as the workflow service.</param>
/// <param name="views">The cards.</param>
/// <param name="ledger">How far the views must be.</param>
/// <param name="progress">How far the views are.</param>
internal sealed class CardProofGate(
    DeterministicProofRunner runner, ProofTargets targets, ICallerContextAccessor callers,
    IBoardViewReader views, IBoardLedger ledger, IProjectorStatus progress)
{
    private const string ProofCodes = "SND-PROOF-";

    /// <summary>Says whether the card is proven at a commit.</summary>
    /// <param name="card">The card.</param>
    /// <param name="head">The commit, or null for the live head.</param>
    /// <param name="run">True to run the board's command first.</param>
    /// <param name="cancellationToken">Cancels the run and the reads.</param>
    /// <returns>The reading.</returns>
    internal async ValueTask<Result<ProofGateReading>> Evaluate(BoardCardId card, string? head, bool run, CancellationToken cancellationToken)
    {
        var at = head?.ToLowerInvariant();
        if (at is null)
        {
            var target = await targets.Find(card.Value, head: null, cancellationToken).ConfigureAwait(false);
            if (target.IsError)
            {
                return Unproven(string.Empty, target.Error, ran: null);
            }

            at = target.Value.Head;
        }

        var before = await Card(card, cancellationToken).ConfigureAwait(false);
        if (before.IsError)
        {
            return before.Error;
        }

        return run && before.Value.ProofPolicy is not { Mode: ProofPolicyMode.Exempt }
            ? await RunThenRead(card, at, cancellationToken).ConfigureAwait(false)
            : Read(before.Value, at);
    }

    private async ValueTask<Result<ProofGateReading>> RunThenRead(BoardCardId card, string at, CancellationToken cancellationToken)
    {
        using var entered = callers.EnterService("workflow");
        var (made, ran) = await runner.Attempt(new RunBoardProofRequest(card.Value, at), cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return Unproven(at, made.Error, ran);
        }

        var row = await Card(card, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : Read(row.Value, at) with { ExitCode = ran?.ExitCode ?? -1 };
    }

    private async ValueTask<Result<BoardCardRow>> Card(BoardCardId card, CancellationToken cancellationToken)
    {
        var row = await CardAutomationGate.Fresh(views, ledger, progress, card, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error
            : row.Value is { } found ? found
            : SindriErrors.CardNotFound.With($"No card {card.Value}");
    }

    private static ProofGateReading Read(BoardCardRow card, string head)
    {
        var proof = card.ProofSummary;
        if (BoardCardExemptions.Holds(card.ProofPolicy, head))
        {
            // why it still needs a look: an exemption says that nothing was checked, so a person decides
            return new ProofGateReading(head, Proven: true, NeedsSubjective: true, $"The owner exempted {head[..8]}: {card.ProofPolicy?.Reason}",
                Provenance: ProofSources.OwnerExempt);
        }

        return BoardCardProofSummary.MergeProblem(proof, head, automatic: false, card.ProofPolicy) is { } problem
            ? new ProofGateReading(head, Proven: false, NeedsSubjective: false, $"Not proven: {problem}", proof?.PrimaryOutcome, proof?.Provenance)
            : new ProofGateReading(head, Proven: true, proof?.NeedsSubjectiveSignoff == true, "Proven at this commit", proof?.PrimaryOutcome,
                proof?.Provenance);
    }

    // why only the proof's own codes: a forge or a store that did not answer says nothing about the proof, so that stays an error and the step can run again
    private static Result<ProofGateReading> Unproven(string head, Error error, ProofCommandRun? ran) =>
        error.Code.StartsWith(ProofCodes, StringComparison.Ordinal)
            && !string.Equals(error.Code, SindriErrors.ProofStoreUnusable.Code, StringComparison.Ordinal)
            ? new ProofGateReading(head, Proven: false, NeedsSubjective: false, error.Message)
            {
                FailureKind = ProofFailures.Of(error.Code),
                ExitCode = ran?.ExitCode ?? -1,
                StderrTail = ran?.Stderr ?? string.Empty,
            }
            : error;
}
