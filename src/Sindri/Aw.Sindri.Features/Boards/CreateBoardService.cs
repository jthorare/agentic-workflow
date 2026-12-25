using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Makes a board (issue 5044; desk, and an agent session may run it): the name is checked (<see cref="DefaultBoard.Name"/>) and scrubbed, a typed repo must be one of the live
/// profile's (by its profile name or its origin's 'owner/name') with a usable origin, and no board reading the same repo may hold the name already (case ignored): SND-BOARD-409.
/// It records 'board.created' with the default columns under a new 'brd_' id. Its catalog row reads the views, and the name check also counts the boards recorded a moment ago (<see cref="DefaultBoardsSeen"/>).
/// </summary>
/// <param name="views">The boards.</param>
/// <param name="repos">The live profile's repos.</param>
/// <param name="writer">Records the board.</param>
/// <param name="scrubber">Redacts the name.</param>
/// <param name="callers">The caller: the command id.</param>
/// <param name="ids">The id source for the board.</param>
/// <param name="seen">The recorded boards the views don't hold yet.</param>
/// <param name="linearSync">Best-effort initial Linear project sync when a project key is supplied; optional for unit tests.</param>
internal sealed class CreateBoardService(
    IViewReader views,
    BoardRepos repos,
    BoardWriter writer,
    ITextScrubber scrubber,
    ICallerContextAccessor callers,
    IIdGenerator ids,
    DefaultBoardsSeen seen,
    BoardLinearProjectSync? linearSync = null)
    : IService<CreateBoardRequest, CreateBoardResponse>
{
    public async ValueTask<Result<CreateBoardResponse>> Handle(CreateBoardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("CreateBoard needs a caller");
        }

        var board = await NewBoard(request, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var recorded = await writer.Record(board.Value, cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        // why: a list, a show or a second create may come before the projector folds this one
        seen.Wait(recorded.Value.Board);
        var seq = await InitialSyncSequence(recorded.Value.Board, recorded.Value.Sequence, cancellationToken).ConfigureAwait(false);
        return new CreateBoardResponse(new CommandAccepted(caller.CommandId, seq), recorded.Value.Board);
    }

    // the checked request as the event that records it
    private async ValueTask<Result<BoardCreated>> NewBoard(CreateBoardRequest request, CancellationToken cancellationToken)
    {
        if (DefaultBoard.Name(request.Name) is not { } typed || DefaultBoard.Name(DefaultBoard.Cut(scrubber.Scrub(typed))) is not { } name)
        {
            return SindriErrors.InvalidInput.With($"a board name is 1 to {DefaultBoard.MaxName} characters on one line");
        }

        var repo = await Repo(request.Repo, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var project = await BoardLinearProjectSync.ResolveProjectKey(views, request.ProjectKey, cancellationToken).ConfigureAwait(false);
        if (project.IsError)
        {
            return project.Error;
        }

        var check = await EnsureNameFree(repo.Value, name, cancellationToken).ConfigureAwait(false);
        if (check.IsError)
        {
            return check.Error;
        }

        BoardAssignee? assignee = null;
        if (request.AssignedToMe)
        {
            var bound = await Assignee(name, project.Value, cancellationToken).ConfigureAwait(false);
            if (bound.IsError)
            {
                return bound.Error;
            }

            assignee = bound.Value;
        }

        return new BoardCreated(BoardId.From("brd_" + ids.NewId().ToString("N", CultureInfo.InvariantCulture)), name, DefaultBoard.Columns, repo.Value, project.Value, assignee);
    }

    private async ValueTask<Result<BoardAssignee>> Assignee(string name, string? project, CancellationToken cancellationToken)
    {
        if (project is not null)
        {
            return SindriErrors.InvalidInput.With("a board follows a Linear project or your assignments, not both");
        }

        if (string.Equals(name, TriageBoardIntake.BoardName, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.InvalidInput.With("Triage receives intake; pick another name for the Assigned to me board");
        }

        return linearSync is null
            ? SindriErrors.InvalidInput.With("Linear isn't connected")
            : await linearSync.Connected(cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> EnsureNameFree(string? repo, string name, CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        return boards.Value.Concat(seen.Waiting(boards.Value)).Any(b => !b.Archived && DefaultBoard.Reads(b, repo) && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))
            ? SindriErrors.BoardNameTaken.With($"A board named '{name}' already exists for {repo ?? "every repo"} (sindri board list shows them). Pick another name.")
            : Unit.Value;
    }

    // Best-effort initial sync: a Linear hiccup or unconnected source never fails board creation itself.
    private async ValueTask<long> InitialSyncSequence(BoardRow board, long createdSequence, CancellationToken cancellationToken)
    {
        if ((board.ProjectKey is null && board.Assignee is null) || linearSync is null)
        {
            return createdSequence;
        }

        var synced = await linearSync.SyncBoard(board, cancellationToken).ConfigureAwait(false);
        return synced.IsSuccess && synced.Value.Sequence is { } syncSeq && syncSeq > createdSequence ? syncSeq : createdSequence;
    }

    // the 'owner/name' a typed repo stands for: null when none was typed
    private async ValueTask<Result<string?>> Repo(string? typed, CancellationToken cancellationToken)
    {
        if (typed is null)
        {
            return Results.Success<string?>(value: null);
        }

        var read = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var wanted = typed.Trim();
        var named = read.Value.Where(r => Same(r.Checkout.Name, wanted) || Same(r.Repo, wanted)).ToList();
        if (named.Find(static r => r.Repo is not null).Repo is { } repo)
        {
            return repo;
        }

        return named.Count == 0
            ? SindriErrors.InvalidInput.With($"'{wanted}' is not a repo of the profile (sindri setup lists them; add one with sindri repo add <path>)")
            : SindriErrors.InvalidInput.With($"the repo '{named[0].Checkout.Name}' has no origin of the form owner/name, so a board can't read its PRs (make the board without --repo)");
    }

    private static bool Same(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
