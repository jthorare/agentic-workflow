using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a binding needs before it may be saved: its board, its workflow's active revision and no circle of columns (<see cref="BoardBindings"/>, continued).</summary>
internal sealed partial class BoardBindings
{
    // a binding saved while it is paused or disabled is checked when it is switched back on
    private async ValueTask<Error?> ClosedBySaving(BoardBindingRow? existing, BoardBindingId id, ResolvedBinding r, CancellationToken cancellationToken) =>
        existing is null or { Paused: false, Disabled: false }
            ? await ClosedCircle(id, r.Board.Id, (r.Column, r.Event, r.Destinations), cancellationToken).ConfigureAwait(false)
            : null;

    private async ValueTask<Error?> ClosedBySwitchingOn(SetBoardBindingStateRequest request, BoardBindingRow current, CancellationToken cancellationToken) =>
        request is { Paused: false, Disabled: false } && (current.Paused || current.Disabled)
            ? await ClosedCircle(current.Id, current.Board, (current.Column, current.Event, ColumnOutcomes.Destinations(current.OutcomeDestination, current.OutcomeRoutes)), cancellationToken).ConfigureAwait(false)
            : null;

    // the refusal when the binding would close a circle of columns (issue 5567), or the read's own error; null when it may be saved or switched on
    private async ValueTask<Error?> ClosedCircle(BoardBindingId id, BoardId board, (string Column, string Event, IReadOnlyList<string> Destinations) binding, CancellationToken cancellationToken)
    {
        if (binding.Destinations.Count == 0)
        {
            return null;
        }

        var rows = await Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        return binding.Destinations.Select(to => BoardBindingCircles.Find(rows.Value, id, binding.Column, binding.Event, to)).FirstOrDefault(static c => c is not null) is { } circle
            ? SindriErrors.BoardBindingLoop.With($"with Auto-move a card would go round for ever: {string.Join(" -> ", circle)}. Pick another outcome column, or pause one of the other bindings of the circle")
            : null;
    }

    private async ValueTask<Result<ResolvedBinding>> ResolveForSave(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        if (request.Skills is { } skills)
        {
            return await ResolveSkills(request, skills, cancellationToken).ConfigureAwait(false);
        }

        if (request.OutcomeRoutes is { Count: > 0 })
        {
            return SindriErrors.InvalidInput.With("outcomeRoutes go with a column's skills; a workflow's rule takes outcomeDestination; nothing was saved");
        }

        if (!WorkflowSlug.TryFrom(request.Workflow ?? string.Empty, out var slug))
        {
            return SindriErrors.InvalidInput.With($"'{request.Workflow}' is not a valid workflow slug");
        }

        var board = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var pinned = await ResolveActiveWorkflow(slug, cancellationToken).ConfigureAwait(false);
        if (pinned.IsError)
        {
            return pinned.Error;
        }

        var validated = BoardBindingRules.Validate(board.Value, new BoardBindingDraft(request.Column, request.Event, request.ActionName, request.OutcomeDestination, pinned.Value.SpecHash));
        return validated.IsError
            ? validated.Error
            : new ResolvedBinding(board.Value, slug, pinned.Value.Revision, pinned.Value.SpecHash, validated.Value.Column, validated.Value.Event, validated.Value.OutcomeDestination, Skills: null);
    }

    private async ValueTask<Result<ResolvedBinding>> ResolveSkills(SaveBoardBindingRequest request, IReadOnlyList<BoardColumnSkill> skills, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Workflow) || request.InputMap is not null || !string.IsNullOrWhiteSpace(request.Id))
        {
            return SindriErrors.InvalidInput.With("a column's skills take no workflow, inputMap or id; nothing was saved");
        }

        if (skills.Count is 0 or > MaxSkills || !skills.All(Usable))
        {
            return SindriErrors.InvalidInput.With("a column takes 1 to 20 skills, each a 'name' or 'plugin:name', with an output name when the input is a path and only then; nothing was saved");
        }

        var board = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var validated = BoardBindingRules.Validate(board.Value, new BoardBindingDraft(request.Column, request.Event, request.ActionName, request.OutcomeDestination, SpecHash: null) { HasSkills = true });
        if (validated.IsError)
        {
            return validated.Error;
        }

        var routes = ColumnOutcomes.Routes(board.Value, validated.Value.Column, request.OutcomeRoutes);
        return routes.IsError
            ? routes.Error
            : new ResolvedBinding(board.Value, Slug: null, ActiveRevision: 0, SpecHash: null, validated.Value.Column, validated.Value.Event, validated.Value.OutcomeDestination, skills) { OutcomeRoutes = routes.Value };
    }

    private static bool Usable(BoardColumnSkill? skill) =>
        skill is { Skill: { } name } && ColumnSkillLine.Name.IsMatch(name) && Enum.IsDefined(skill.Input)
        && (skill.Input == ColumnSkillInput.Path ? skill.Output is { } output && ColumnSkillLine.Name.IsMatch(output) : skill.Output is null);

    private async ValueTask<Result<(int Revision, string SpecHash)>> ResolveActiveWorkflow(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var wf = await FindWorkflow(slug, cancellationToken).ConfigureAwait(false);
        if (wf.IsError)
        {
            return wf.Error;
        }

        if (wf.Value.ActiveRevision is not { } activeRev)
        {
            return SindriErrors.BoardBindingStale.With($"Workflow '{slug.Value}' has no active revision; activate a revision before binding it to a board");
        }

        var rev = await workflows.GetRevision(wf.Value.Id, activeRev, cancellationToken).ConfigureAwait(false);
        return rev.IsError ? rev.Error : (activeRev, GraphJson.Hash(rev.Value.Spec));
    }

    internal async ValueTask<Result<BoardRow>> LoadBoard(string boardText, CancellationToken cancellationToken)
    {
        if (!BoardId.TryFrom(boardText, out var boardId))
        {
            return SindriErrors.InvalidInput.With($"'{boardText}' is not a valid board id");
        }

        var ready = await ViewsReady.Wait(progress, Ledger, "board wasn't read", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var board = await Views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : board.Value is { Archived: false } row ? row : SindriErrors.BoardNotFound.With($"No board {boardId.Value}");
    }

    private async ValueTask<Result<WorkflowRecord>> FindWorkflow(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return listed.Value.FirstOrDefault(w => string.Equals(w.Slug.Value, slug.Value, StringComparison.Ordinal))
            ?? (Result<WorkflowRecord>)SindriErrors.GraphNotFound.With($"No workflow '{slug.Value}'");
    }
}
