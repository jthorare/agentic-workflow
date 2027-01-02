using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// 'sindri board enable-proof-gate': makes the board's proof workflows, adds the 'Proof Gate' column, saves the settings, and binds the columns that have no rule yet.
/// Only the owner may: it decides what merges. Each step can run again, so a run that stopped half way is finished by running it once more.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="views">The boards.</param>
/// <param name="repos">The profile's checkouts.</param>
/// <param name="workflows">Makes the workflows.</param>
/// <param name="settings">Saves the settings and the column.</param>
/// <param name="rules">Binds the columns.</param>
// why ungated: each of its steps is a command that takes the gate itself
[AwUngatedCommand]
internal sealed class EnableBoardProofGateService(ICallerContextAccessor callers, IBoardViewReader views, BoardRepos repos, BoardProofWorkflows workflows,
    IService<SetBoardSettingsRequest, BoardSettingsResponse> settings, BoardProofRules rules)
    : IService<EnableBoardProofGateRequest, EnableBoardProofGateResponse>
{
    public async ValueTask<Result<EnableBoardProofGateResponse>> Handle(EnableBoardProofGateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "putting the proof gate on a board") is { } refused)
        {
            return refused;
        }

        var by = callers.Current?.Actor ?? string.Empty;   // never empty: the check above refuses a call without a caller

        if (request.ProofRunner is { } runner && !runner.IsValid())
        {
            return SindriErrors.InvalidInput.With("the proof command needs a program, and a time limit of 10 to 900 seconds; nothing was changed");
        }

        var board = await Board(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var checkout = await Checkout(board.Value, cancellationToken).ConfigureAwait(false);
        if (checkout.IsError)
        {
            return checkout.Error;
        }

        var made = await workflows.Install(board.Value.Id, checkout.Value.Name, checkout.Value.Path, by, cancellationToken).ConfigureAwait(false);
        return made.IsError ? made.Error : await Apply(request, board.Value, made.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<EnableBoardProofGateResponse>> Apply(
        EnableBoardProofGateRequest request, BoardRow board, IReadOnlyList<BoardProofWorkflow> made, CancellationToken cancellationToken)
    {
        var saved = await settings.Handle(
            new SetBoardSettingsRequest(board.Id.Value, AutoMergeProven: request.AutoMergeProven ? true : null,
                ClosePolicy: Policy(request, board.ClosePolicy), ProofRunner: request.ProofRunner)
            {
                NewColumn = BoardRow.ProofGateColumn,
            },
            cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var bound = await rules.Save(saved.Value, cancellationToken).ConfigureAwait(false);
        return bound.IsError ? bound.Error : new EnableBoardProofGateResponse(saved.Value.Board, made, bound.Value, [.. Notes(saved.Value.Board, made)]);
    }

    private async ValueTask<Result<BoardRow>> Board(string typed, CancellationToken cancellationToken)
    {
        if (!BoardId.TryFrom(typed, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{typed}' is not a board id");
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error
            : board.Value is null ? SindriErrors.BoardNotFound.With($"No board {id.Value} (sindri board list shows them)")
            : board.Value.Archived ? SindriErrors.InvalidInput.With($"The board {id.Value} is archived (fix: sindri board archive {id.Value} --restore)")
            : board.Value;
    }

    private async ValueTask<Result<(string Name, string Path)>> Checkout(BoardRow board, CancellationToken cancellationToken)
    {
        if (board.Repo is not { } repo)
        {
            return SindriErrors.InvalidInput.With("The board names no repository, so there is nothing to prove a card in; nothing was changed");
        }

        var read = await repos.Read(cancellationToken, forRead: false).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value.FirstOrDefault(r => string.Equals(r.Repo, repo, StringComparison.OrdinalIgnoreCase)).Checkout is { } found
            ? (found.Name, found.Path)
            : SindriErrors.ProofCommandMissing.With($"No repository of the profile is {repo}; nothing was changed (fix: add it to the profile)");
    }

    // why or: the command only switches on, so a rule the board has stays
    private static BoardClosePolicy? Policy(EnableBoardProofGateRequest request, BoardClosePolicy? before) =>
        request is { RequireSweeps: false, RequireLiveAppPack: false }
            ? null
            : new BoardClosePolicy(request.RequireSweeps || before?.RequireSweeps == true, request.RequireLiveAppPack || before?.RequireLiveAppPack == true);

    private static IEnumerable<string> Notes(BoardRow board, IReadOnlyList<BoardProofWorkflow> made)
    {
        if (board.ProofRunner is null)
        {
            yield return $"The board has no proof command, so every card stays in {BoardRow.ProofGateColumn}. "
                + $"Run: sindri board settings {board.Id.Value} --proof-runner-mode cli --proof-runner-cmd <program> <arguments>";
        }

        if (!board.AutoMove)
        {
            yield return $"Auto-move is off, so a proven card waits for you to move it. Run: sindri board settings {board.Id.Value} --auto-move on";
        }

        yield return $"The board can close only with a proven card '{BoardProofTemplates.AuditCard}'. "
            + $"Without one, run: sindri board card add {board.Id.Value} --title \"{BoardProofTemplates.AuditCard}\"";

        foreach (var off in made.Where(static w => !w.On))
        {
            yield return off.Problem is { } problem
                ? $"{off.Slug} was not made: {problem} (correct it and run this command again)"
                : $"{off.Slug} starts agents and is off. Turn it on with: sindri wf activate {off.Slug}";
        }
    }
}
