using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>
/// Proves a card with the command the owner set on its board, on a clean checkout of the pull request's live head. It calls no model, and it never runs the check an agent froze on the card.
/// Only the owner and a workflow step may start it.
/// </summary>
/// <param name="callers">Who asks.</param>
/// <param name="targets">The card's pull request.</param>
/// <param name="repos">The profile's checkouts.</param>
/// <param name="commands">Runs the command.</param>
/// <param name="recorder">Writes the proof.</param>
/// <param name="ids">Names the run.</param>
internal sealed class DeterministicProofRunner(
    ICallerContextAccessor callers, ProofTargets targets, BoardRepos repos, IProofCommands commands,
    ProofPackRecorder recorder, IIdGenerator ids)
    : IService<RunBoardProofRequest, ProveFixResult>
{
    private const int ErrorInReason = 400;

    public async ValueTask<Result<ProveFixResult>> Handle(RunBoardProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await Attempt(request, cancellationToken).ConfigureAwait(false)).Made;
    }

    /// <summary>Runs the command and keeps how it ended beside the proof, for a caller that has to say why there is none.</summary>
    /// <param name="request">The card and the commit.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The attempt.</returns>
    internal async ValueTask<ProofAttempt> Attempt(RunBoardProofRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(callers.Current?.Actor, WorkflowBoardCardMover.Actor, StringComparison.Ordinal)
            && OwnerCaller.RefusalUnlessOwner(callers, "running a board's proof command") is { } refused)
        {
            return new ProofAttempt(refused);
        }

        var target = await targets.Find(request.Card, request.Head ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return new ProofAttempt(target.Error);
        }

        if (target.Value.Board.ProofRunner is not { } config || !config.IsValid())
        {
            return new ProofAttempt(SindriErrors.ProofCommandMissing.With(
                $"The board {target.Value.Board.Id.Value} has no proof command "
                + $"(fix: sindri board settings {target.Value.Board.Id.Value} --proof-runner-mode cli --proof-runner-cmd <program> <arguments>)"));
        }

        if (target.Value.Card.ProofPolicy is { Mode: ProofPolicyMode.Exempt })
        {
            return new ProofAttempt(SindriErrors.ProofPolicyUnsatisfied.With(
                "The owner exempted this card from a proof, so nothing ran "
                + $"(fix: sindri board card proof-policy {target.Value.Card.Id.Value} --mode invariant-only)"));
        }

        var path = await Checkout(target.Value, cancellationToken).ConfigureAwait(false);
        return path.IsError ? new ProofAttempt(path.Error) : await Prove(target.Value, config, path.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<ProofAttempt> Prove(ProofTarget target, ProofRunnerConfig config, string path, CancellationToken cancellationToken)
    {
        var run = ProofSources.RunName + ids.New<CommandId>().Value.ToString("N", CultureInfo.InvariantCulture);
        var policy = target.Card.ProofPolicy?.Mode ?? config.EffectiveDefaultPolicy();
        var ask = new ProofCommandAsk(path, target.Pull, target.Head, target.Card.Id, run, config)
        {
            Policy = policy,
            Repo = target.Repo,
            BaseBranch = target.BaseBranch,
            BaseSha = target.BaseSha,
        };
        var ran = await commands.Run(ask, cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return new ProofAttempt(ran.Error);
        }

        var (content, pack) = Read(target, config, ran.Value);
        if (content.IsError)
        {
            return new ProofAttempt(Why(content.Error, ran.Value), ran.Value);
        }

        if (ProofPolicies.Problem(content.Value, policy) is { } lacking)
        {
            return new ProofAttempt(lacking, ran.Value);
        }

        // why again: the command may run for minutes, and a proof of a head that was replaced meanwhile proves nothing about the card
        var now = await targets.Find(target.Card.Id.Value, target.Head, cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            return new ProofAttempt(now.Error, ran.Value);
        }

        var found = content.Value with { NeedsSubjective = content.Value.NeedsSubjective || config.NeedsSubjective || ran.Value.RunnerChanged };
        var reason = "The board's proof command passed on a clean checkout"
            + (ran.Value.RunnerChanged ? ". The pull request changes the benchmark's own file, and the base's version ran" : string.Empty);
        var source = new ProofPackSource(run, reason, ran.Value.Pictures) { Visuals = ran.Value.Visuals };
        return new ProofAttempt(await recorder.Record(target, pack, found, source, cancellationToken).ConfigureAwait(false), ran.Value);
    }

    // why: a command that ended with 0 and left nothing usable is as broken as one that crashed; only a failed proof is the change's fault
    private static Error Why(Error error, ProofCommandRun ran)
    {
        var code = ProofFailures.Of(error.Code) == ProofFailureKind.AssertionFailed ? SindriErrors.ProofCommandFailed : SindriErrors.ProofToolError;
        var complaint = SafeText.Line(ran.Stderr, int.MaxValue);
        return ran.ExitCode == 0 || complaint.Length == 0
            ? code.With(error.Message)
            : code.With($"{error.Message}: {(complaint.Length <= ErrorInReason ? complaint : complaint[^ErrorInReason..])}");
    }

    // why the exit code first in every mode: a pack that was written before the command failed proves nothing
    private static (Result<ProofPackContent> Content, ReadOnlyMemory<byte> Pack) Read(ProofTarget target, ProofRunnerConfig config, ProofCommandRun ran)
    {
        if (config.Mode is ProofRunnerMode.CliStdout or ProofRunnerMode.PairedBenchmark || ran.ExitCode != 0)
        {
            var printed = ran is { ExitCode: 0, Benchmark: { } samples }
                ? PairedBenchmarkEvaluator.Evaluate(samples, config.Benchmark ?? new ProofBenchmarkConfig())
                : StdoutOutcomeParser.Parse(ran.ExitCode, ran.Stdout);
            return (printed, printed.IsError ? default : PackOutcomeExtractor.Write(target.Card.Id, target.Head, printed.Value));
        }

        return ran.Pack is { } pack
            ? (PackOutcomeExtractor.Extract(pack, target.Card.Id, target.Head), pack)
            : (SindriErrors.ProofOutcomeMissing.With("The proof command wrote no pack.json to $SINDRI_PROOF_DIR"), default);
    }

    private async ValueTask<Result<string>> Checkout(ProofTarget target, CancellationToken cancellationToken)
    {
        if (target.Board.Repo is not { } repo || !string.Equals(repo, target.Repo, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.ProofCommandMissing.With(
                "The card's pull request is not in the board's repository, so the board's proof command says nothing about it");
        }

        var read = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var found = read.Value.FirstOrDefault(r => string.Equals(r.Repo, repo, StringComparison.OrdinalIgnoreCase));
        return found.Checkout is { } checkout
            ? checkout.Path
            : SindriErrors.ProofCommandMissing.With($"No repository of the profile is {repo}, so there is no checkout to prove it from");
    }
}
