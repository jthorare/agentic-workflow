using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>A column's own rule: its skills, the workflow that runs before them, guidance, offered workflows and scoped memories (<see cref="BoardBindings"/>, continued). A part the request leaves out stays as it was.</summary>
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

        var pin = await Pinned(request, cancellationToken).ConfigureAwait(false);
        if (pin.IsError)
        {
            return pin.Error;
        }

        var validated = BoardBindingRules.Validate(board.Value, Drafted(request, pin.Value));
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
        return stored.IsError ? stored.Error : Merged(request, (board.Value, column, on, destination), (offered.Value, routes.Value, pin.Value), stored.Value);
    }

    private static BoardBindingDraft Drafted(SaveBoardBindingRequest request, Pin? pin) =>
        new(request.Column, request.Event, request.ActionName, request.OutcomeDestination, pin?.SpecHash)
        {
            HasSkills = true,
            HasWorkflow = pin is not null,
            MaxAutoEntries = request.MaxAutoEntries,
        };

    // the workflow the request names, at its active revision; null when it names none
    private async ValueTask<Result<Pin?>> Pinned(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        if (!request.PinsWorkflow)
        {
            return Results.Success<Pin?>(value: null);
        }

        if (!WorkflowSlug.TryFrom(request.Workflow ?? string.Empty, out var slug))
        {
            return SindriErrors.InvalidInput.With($"'{request.Workflow}' is not a valid workflow slug");
        }

        var active = await ResolveActiveWorkflow(slug, cancellationToken).ConfigureAwait(false);
        return active.IsError ? active.Error : new Pin(slug, active.Value.Revision, active.Value.SpecHash, request.InputMap);
    }

    private static Result<ResolvedBinding> Merged(
        SaveBoardBindingRequest request,
        (BoardRow Board, string Column, string Event, string? Destination) at,
        (IReadOnlyList<WorkflowSlug>? Offered, IReadOnlyDictionary<string, string>? Routes, Pin? Pin) extras,
        BoardBindingRow? stored)
    {
        var before = InUse(stored);
        var skills = Sent(request.Skills, before);
        var pin = PinOf(request, extras.Pin, before);
        if (Unfit(request, stored, skills, pin) is { } unfit)
        {
            return unfit;
        }

        var kept = Replaces(request, pin) ? null : before;
        var (memoryNames, memoryLimit) = Memories(request, stored);
        var destination = Destination(at.Destination, kept, skills, pin);
        var limit = request.MaxAutoEntries ?? kept?.MaxAutoEntries;
        return new ResolvedBinding(at.Board, Slug: null, ActiveRevision: 0, SpecHash: null, at.Column, at.Event, destination, skills, limit)
        {
            OutcomeRoutes = skills.Count == 0 ? null : extras.Routes,
            Guidance = Guided(request.Guidance, stored),   // why: also of a removed rule, or an agent that may not write it could clear it by removing the rule
            Workflows = Listed(extras.Offered, before),
            MemoryNames = memoryNames,   // why: also of a removed rule, or an agent that may not write it could clear it by disabling and re-saving the rule
            MemoryLimit = memoryLimit,
            Filter = request.Filter ?? kept?.Filter,
            Read = stored?.Revision ?? 0,
        }.Running(pin);
    }

    // why: a save of another part must not approve a newer revision, so the pin stays as it was saved
    private static Pin? PinOf(SaveBoardBindingRequest request, Pin? named, BoardBindingRow? before) =>
        request.ClearsWorkflow ? null
        : named is null && before is { Workflow: { } slug, SpecHash: { } hash }
            ? new Pin(slug, before.WorkflowRevision, hash, request.InputMap ?? before.InputMap)
        : named;

    // why: a save of the skills that names no workflow, such as the app's, leaves a pinned workflow with the outcome column, filter and limit it was approved with
    private static bool Replaces(SaveBoardBindingRequest request, Pin? pin) => request.Skills is not null && (request.Workflow is not null || pin is null);

    private static string? Destination(string? asked, BoardBindingRow? kept, IReadOnlyList<BoardColumnSkill> skills, Pin? pin) =>
        skills.Count == 0 && pin is null ? null : asked ?? kept?.OutcomeDestination;

    private static Error? Unfit(SaveBoardBindingRequest request, BoardBindingRow? stored, IReadOnlyList<BoardColumnSkill> skills, Pin? pin)
    {
        if (skills.Count == 0 && (request.OutcomeRoutes is { Count: > 0 } || (pin is null && !string.IsNullOrWhiteSpace(request.OutcomeDestination))))
        {
            return SindriErrors.InvalidInput.With("outcomeRoutes need at least one skill on the column, and outcomeDestination a skill or a "
                + "workflow; nothing was saved");
        }

        if (pin is null && (request.InputMap is not null || request.WorkflowOrder is not null))
        {
            return SindriErrors.InvalidInput.With("inputMap and workflowOrder go with a workflow, and the column's rule has none; nothing was saved");
        }

        return stored is null
            && request is { ClearsWorkflow: true, Skills: null or { Count: 0 }, Guidance: null, Workflows: null, MemoryNames: null, MemoryLimit: null }
            ? SindriErrors.InvalidInput.With("the column has no rule whose workflow could be taken away; nothing was saved")
            : null;
    }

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

    private static Error? Unusable(SaveBoardBindingRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Id))
        {
            return SindriErrors.InvalidInput.With("a column has one rule of its own, so its skills, guidance, workflows and memories take no id; "
                + "nothing was saved");
        }

        if (request.WorkflowOrder is { } order && order != EnterWorkflowOrder.BeforeSkills)
        {
            return SindriErrors.InvalidInput.With("workflowOrder is 'beforeSkills'; nothing was saved");
        }

        // why: an empty list drops the skills of a column that keeps its guidance, workflows or memories
        var empty = request is
        {
            Workflow: null, Skills.Count: 0, Guidance: null, Workflows: null, MemoryNames: null, MemoryLimit: null, ClearMemoryNames: false,
        };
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

    // the workflow a column's rule runs, as it was approved
    private sealed record Pin(WorkflowSlug Slug, int Revision, string SpecHash, IReadOnlyDictionary<string, string>? InputMap);

    private static bool Usable(BoardColumnSkill? skill) =>
        skill is { Skill: { } name } && ColumnSkillLine.Name.IsMatch(name) && Enum.IsDefined(skill.Input) && ColumnSkillArgs.Usable(skill.Args)
        && (skill.Input == ColumnSkillInput.Path ? string.IsNullOrEmpty(skill.Output) || ColumnSkillLine.Name.IsMatch(skill.Output) : skill.Output is null);
}
