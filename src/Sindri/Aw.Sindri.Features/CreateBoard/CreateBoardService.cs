using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.CreateBoard;

/// <summary>
/// Makes a board (issue 5044; desk, and an agent session may run it): the name is checked (<see cref="DefaultBoard.Name"/>) and scrubbed, a typed repo must be one of the live
/// profile's (by its profile name or its origin's 'owner/name') with a usable origin, and no board reading the same repo may hold the name already (case ignored): SND-BOARD-409.
/// It appends 'board.created' with the default columns under a new 'brd_' id. Its catalog row reads the views, so the name check sees every board recorded before it.
/// </summary>
/// <param name="views">The boards.</param>
/// <param name="approvals">The live profile's repos.</param>
/// <param name="tree">Reads a checkout's origin.</param>
/// <param name="ledger">Appends the event.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="scrubber">Redacts the name.</param>
/// <param name="callers">The caller: the command id.</param>
/// <param name="ids">The id source for the board.</param>
/// <param name="clock">Dates the answer's row.</param>
internal sealed class CreateBoardService(
    IViewReader views, IApprovedProfile approvals, IRepoScanTree tree, ILedgerStore ledger, HeldLease held, EventFactory events, ITextScrubber scrubber, ICallerContextAccessor callers, IIdGenerator ids, TimeProvider clock)
    : IService<CreateBoardRequest, CreateBoardResponse>
{
    public async ValueTask<Result<CreateBoardResponse>> Handle(CreateBoardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var begun = ProjectWrite.Begin(callers, held, "CreateBoard");
        if (begun.IsError)
        {
            return begun.Error;
        }

        if (DefaultBoard.Name(request.Name) is not { } typed || DefaultBoard.Name(scrubber.Scrub(typed)) is not { } name)
        {
            return SindriErrors.InvalidInput.With($"a board name is 1 to {DefaultBoard.MaxName} characters on one line");
        }

        var repo = await Repo(request.Repo, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        if (boards.Value.Any(b => DefaultBoard.Reads(b, repo.Value) && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return SindriErrors.BoardNameTaken.With($"A board named '{name}' already exists for {repo.Value ?? "every repo"} (sindri board list shows them). Pick another name.");
        }

        var (caller, grant) = begun.Value;
        var created = new BoardCreated(BoardId.From("brd_" + ids.NewId().ToString("N", CultureInfo.InvariantCulture)), name, DefaultBoard.Columns, repo.Value);
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCreated, created, $"{EventTypes.BoardCreated}:{created.Board.Value}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new CreateBoardResponse(new CommandAccepted(caller.CommandId, appended.Value.Sequence), new BoardRow(created.Board, created.Name, created.Columns, created.Repo, clock.GetUtcNow()));
    }

    // the 'owner/name' a typed repo stands for: null when none was typed
    private async ValueTask<Result<string?>> Repo(string? typed, CancellationToken cancellationToken)
    {
        if (typed is null)
        {
            return Results.Success<string?>(value: null);
        }

        var profile = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        var wanted = typed.Trim();
        string? named = null;
        foreach (var checkout in profile.Value?.Profile.Repos ?? [])
        {
            var origin = RepoScanRules.Origin(await tree.Origin(checkout.Path, cancellationToken).ConfigureAwait(false))?.Slug;
            if (origin is not null && (string.Equals(origin, wanted, StringComparison.OrdinalIgnoreCase) || string.Equals(checkout.Name, wanted, StringComparison.OrdinalIgnoreCase)))
            {
                return origin;
            }

            named ??= string.Equals(checkout.Name, wanted, StringComparison.OrdinalIgnoreCase) ? checkout.Name : null;
        }

        return named is null
            ? SindriErrors.InvalidInput.With($"'{wanted}' is not a repo of the profile (sindri setup lists them; add one with sindri repo add <path>)")
            : SindriErrors.InvalidInput.With($"the repo '{named}' has no origin of the form owner/name, so a board can't read its PRs (make the board without --repo)");
    }
}
