using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>A column's own rule: its skills, guidance, workflows and scoped memories (<see cref="BoardBindings"/>, continued). A part the request leaves out stays as it was.</summary>
internal sealed partial class BoardBindings
{
    internal const int DefaultMemoryLimit = 5;
    internal const int MaxMemories = 5;
    internal const int MinMemoryLimit = 1;
    internal const int MaxMemoryLimit = 15;
    private const int MaxOffered = 20;

    private async ValueTask<Result<ResolvedBinding>> ResolveColumn(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        if (Unusable(request) is { } unusable)
        {
            return unusable;
        }

        var board = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var validated = BoardBindingRules.Validate(board.Value, new BoardBindingDraft(request.Column, request.Event, request.ActionName, request.OutcomeDestination, SpecHash: null) { HasSkills = true, MaxAutoEntries = request.MaxAutoEntries });
        if (validated.IsError)
        {
            return validated.Error;
        }

        var (column, on, destination) = validated.Value;
        var routes = ColumnOutcomes.Routes(board.Value, column, request.OutcomeRoutes);
        if (routes.IsError)
        {
            return routes.Error;
        }

        var offered = await Offered(request.Workflows, cancellationToken).ConfigureAwait(false);
        if (offered.IsError)
        {
            return offered.Error;
        }

        var stored = await Views.Get<BoardBindingRow>(ViewNames.BoardBindings, BoardBindingRules.IdFor(board.Value.Id, column, on, string.Empty, request.ActionName).Value, cancellationToken).ConfigureAwait(false);
        return stored.IsError ? stored.Error : Merged(request, (board.Value, column, on, destination), (offered.Value, routes.Value), stored.Value);
    }

    private static Result<ResolvedBinding> Merged(
        SaveBoardBindingRequest request,
        (BoardRow Board, string Column, string Event, string? Destination) at,
        (IReadOnlyList<WorkflowSlug>? Offered, IReadOnlyDictionary<string, string>? Routes) extras,
        BoardBindingRow? stored)
    {
        var before = InUse(stored);
        var skills = Sent(request.Skills, before);
        if (skills.Count == 0 && HasOutcome(request))
        {
            return SindriErrors.InvalidInput.With("outcomeDestination and outcomeRoutes need at least one skill on the column; nothing was saved");
        }

        var (memoryNames, memoryLimit) = Memories(request, stored);
        return new ResolvedBinding(at.Board, Slug: null, ActiveRevision: 0, SpecHash: null, at.Column, at.Event, KeptDestination(request, at.Destination, before, skills), skills, request.MaxAutoEntries ?? KeptLimit(request, before))
        {
            OutcomeRoutes = skills.Count == 0 ? null : extras.Routes,
            Guidance = Guided(request.Guidance, stored),   // why: also of a removed rule, or an agent that may not write it could clear it by removing the rule
            Workflows = Listed(extras.Offered, before),
            MemoryNames = memoryNames,   // why: also of a removed rule, or an agent that may not write it could clear it by disabling and re-saving the rule
            MemoryLimit = memoryLimit,
            Filter = request.Filter ?? KeptFilter(request, before),
            Read = stored?.Revision ?? 0,
        };
    }

    private static bool HasOutcome(SaveBoardBindingRequest request) =>
        request.OutcomeRoutes is { Count: > 0 } || !string.IsNullOrWhiteSpace(request.OutcomeDestination);

    private static string? KeptDestination(SaveBoardBindingRequest request, string? destination, BoardBindingRow? before, IReadOnlyList<BoardColumnSkill> skills) =>
        skills.Count == 0 ? null : request.Skills is null ? destination ?? before?.OutcomeDestination : destination;

    // why: a removed rule that is made again starts with no skills, workflows or filter
    private static BoardBindingRow? InUse(BoardBindingRow? stored) => stored is { Disabled: false } ? stored : null;

    private static IReadOnlyList<BoardColumnSkill> Sent(IReadOnlyList<BoardColumnSkill>? skills, BoardBindingRow? before) => skills ?? before?.Skills ?? [];

    private static string? Guided(string? words, BoardBindingRow? stored) =>
        words is null ? stored?.Guidance : string.IsNullOrWhiteSpace(words) ? null : words.Trim();

    private static IReadOnlyList<WorkflowSlug>? Listed(IReadOnlyList<WorkflowSlug>? offered, BoardBindingRow? before) =>
        offered is null ? before?.Workflows : offered.Count == 0 ? null : offered;

    private static (IReadOnlyList<string>? Names, int? Limit) Memories(SaveBoardBindingRequest request, BoardBindingRow? stored)
    {
        if (request.ClearMemoryNames || request.MemoryNames is { Count: 0 })
        {
            return (null, null);
        }

        return (request.MemoryNames is not null ? [.. request.MemoryNames.Distinct(StringComparer.Ordinal)] : stored?.MemoryNames,
            request.MemoryLimit ?? stored?.MemoryLimit);
    }

    // why: a save of the skills replaces the rule's filter, as before; a save of the words or the list alone leaves it
    private static BoardBindingFilter? KeptFilter(SaveBoardBindingRequest request, BoardBindingRow? before) => request.Skills is null ? before?.Filter : null;

    // why: same for maxAutoEntries — editing guidance or offered workflows alone leaves the column's limit
    private static int? KeptLimit(SaveBoardBindingRequest request, BoardBindingRow? before) => request.Skills is null ? before?.MaxAutoEntries : null;

    private static Error? Unusable(SaveBoardBindingRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Workflow) || request.InputMap is not null || !string.IsNullOrWhiteSpace(request.Id))
        {
            return SindriErrors.InvalidInput.With("a column's skills, guidance, workflows and memories take no workflow, inputMap or id; nothing was saved");
        }

        // why: an empty list drops the skills of a column that keeps its guidance, workflows or memories
        var empty = request is { Skills.Count: 0, Guidance: null, Workflows: null, MemoryNames: null, MemoryLimit: null, ClearMemoryNames: false };
        if (empty || request.Skills is { Count: > MaxSkills } || request.Skills?.All(Usable) == false)
        {
            return SindriErrors.InvalidInput.With("a column takes 1 to 20 skills, each a 'name' or 'plugin:name', with an output name only when the input is a path, and fixed arguments of at most 200 letters, digits, dashes and . _ : / = , + with one space between two; nothing was saved");
        }

        return UnusableWords(request.Guidance) ?? UnusableMemories(request);
    }

    private static Error? UnusableMemories(SaveBoardBindingRequest request)
    {
        if (request.ClearMemoryNames && (request.MemoryNames is { Count: > 0 } || request.MemoryLimit is not null))
        {
            return SindriErrors.InvalidInput.With("clearMemoryNames cannot be combined with memoryNames or memoryLimit; nothing was saved");
        }

        if (request.MemoryLimit is { } limit && (limit < MinMemoryLimit || limit > MaxMemoryLimit))
        {
            return SindriErrors.InvalidInput.With("a column's memoryLimit must be between 1 and 15; nothing was saved");
        }

        return request.MemoryNames is { } names ? UnusableMemoryNames(names) : null;
    }

    private static Error? UnusableMemoryNames(IReadOnlyList<string> names)
    {
        HashSet<string> distinct = new(StringComparer.Ordinal);
        foreach (var text in names)
        {
            var parsed = MemoryName.Parse(text ?? string.Empty);
            if (parsed.IsError)
            {
                return SindriErrors.InvalidInput.With($"'{text}' is not a valid memory name; nothing was saved");
            }

            _ = distinct.Add(parsed.Value.Value);
        }

        return distinct.Count > MaxMemories
            ? SindriErrors.InvalidInput.With("a column recalls from at most 5 memories; nothing was saved")
            : null;
    }

    private static Error? UnusableWords(string? guidance) =>
        guidance is { } words && (words.Trim().Length > ColumnBriefText.GuidanceMax || words.Any(static c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            ? SindriErrors.InvalidInput.With($"a column's guidance is plain text of {ColumnBriefText.GuidanceMax} characters at most; nothing was saved")
            : null;

    private async ValueTask<Result<IReadOnlyList<WorkflowSlug>?>> Offered(IReadOnlyList<string>? wanted, CancellationToken cancellationToken)
    {
        if (wanted is null)
        {
            return Results.Success<IReadOnlyList<WorkflowSlug>?>(value: null);
        }

        List<WorkflowSlug> slugs = [];
        foreach (var text in wanted.Distinct(StringComparer.Ordinal))
        {
            if (!WorkflowSlug.TryFrom(text ?? string.Empty, out var slug))
            {
                return SindriErrors.InvalidInput.With($"'{text}' is not a valid workflow slug; nothing was saved");
            }

            slugs.Add(slug);
        }

        if (slugs.Count > MaxOffered)
        {
            return SindriErrors.InvalidInput.With("a column offers 20 workflows at most; nothing was saved");
        }

        var active = await LoadActiveWorkflows(slugs, cancellationToken).ConfigureAwait(false);
        if (active.IsError)
        {
            return active.Error;
        }

        var off = slugs.FindIndex(s => active.Value[s.Value].Revision is null);
        return off >= 0 ? SindriErrors.InvalidInput.With($"no workflow '{slugs[off].Value}' is active; nothing was saved") : slugs;
    }

    private static bool Usable(BoardColumnSkill? skill) =>
        skill is { Skill: { } name } && ColumnSkillLine.Name.IsMatch(name) && Enum.IsDefined(skill.Input) && ColumnSkillArgs.Usable(skill.Args)
        && (skill.Input == ColumnSkillInput.Path ? string.IsNullOrEmpty(skill.Output) || ColumnSkillLine.Name.IsMatch(skill.Output) : skill.Output is null);
}
