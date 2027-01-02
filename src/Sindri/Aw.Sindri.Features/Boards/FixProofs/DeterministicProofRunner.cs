using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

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
    public async ValueTask<Result<ProveFixResult>> Handle(RunBoardProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(callers.Current?.Actor, WorkflowBoardCardMover.Actor, StringComparison.Ordinal)
            && OwnerCaller.RefusalUnlessOwner(callers, "running a board's proof command") is { } refused)
        {
            return refused;
        }

        var target = await targets.Find(request.Card, request.Head ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        if (target.Value.Board.ProofRunner is not { } config || !config.IsValid())
        {
            return SindriErrors.ProofCommandMissing.With(
                $"The board {target.Value.Board.Id.Value} has no proof command "
                + $"(fix: sindri board settings {target.Value.Board.Id.Value} --proof-runner-mode cli --proof-runner-cmd <program> <arguments>)");
        }

        var path = await Checkout(target.Value, cancellationToken).ConfigureAwait(false);
        return path.IsError ? path.Error : await Prove(target.Value, config, path.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ProveFixResult>> Prove(ProofTarget target, ProofRunnerConfig config, string path, CancellationToken cancellationToken)
    {
        var run = ProofSources.RunName + ids.New<CommandId>().Value.ToString("N", CultureInfo.InvariantCulture);
        var ran = await commands.Run(new ProofCommandAsk(path, target.Pull, target.Head, target.Card.Id, run, config), cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return ran.Error;
        }

        var (content, pack) = Read(target, config, ran.Value);
        if (content.IsError)
        {
            return ran.Value is { ExitCode: not 0, Stderr.Length: > 0 }
                ? SindriErrors.ProofCommandFailed.With($"{content.Error.Message}: {SafeLine(ran.Value.Stderr)}")
                : content.Error;
        }

        // why again: the command may run for minutes, and a proof of a head that was replaced meanwhile proves nothing about the card
        var now = await targets.Find(target.Card.Id.Value, target.Head, cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            return now.Error;
        }

        var found = content.Value with { NeedsSubjective = content.Value.NeedsSubjective || config.NeedsSubjective };
        var source = new ProofPackSource(run, "The board's proof command passed on a clean checkout", ran.Value.Pictures);
        return await recorder.Record(target, pack, found, source, cancellationToken).ConfigureAwait(false);
    }

    // why the exit code first in every mode: a pack that was written before the command failed proves nothing
    private static (Result<ProofPackContent> Content, ReadOnlyMemory<byte> Pack) Read(ProofTarget target, ProofRunnerConfig config, ProofCommandRun ran)
    {
        if (config.Mode == ProofRunnerMode.CliStdout || ran.ExitCode != 0)
        {
            var printed = StdoutOutcomeParser.Parse(ran.ExitCode, ran.Stdout);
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

    private static string SafeLine(string text) => new([.. text.Select(static c => char.IsControl(c) ? ' ' : c)]);
}
