using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Creates or updates a column-to-workflow binding on a board (issue 5524; desk). Only a person saves a rule that pins a workflow; an agent session saves a column's skills like a person.</summary>
/// <param name="bindings">The board bindings writer.</param>
/// <param name="progress">Waits for views when re-enabling a previously disabled binding.</param>
/// <param name="callers">The caller.</param>
/// <param name="skills">Refuses a skill the board's repo does not have.</param>
[AwCommand]
internal sealed class SaveBoardBindingService(BoardBindings bindings, IProjectorStatus progress, ICallerContextAccessor callers, ColumnSkillCheck skills)
    : IService<SaveBoardBindingRequest, BoardBindingResponse>
{
    private static readonly TimeSpan _reEnableWait = TimeSpan.FromSeconds(5);

    public async ValueTask<Result<BoardBindingResponse>> Handle(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "SaveBoardBinding");
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (await Refusal(request, caller.Value, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var checkedSkills = await skills.Check(request, cancellationToken).ConfigureAwait(false);
        if (checkedSkills.IsError)
        {
            return checkedSkills.Error;
        }

        var saved = await bindings.Save(request, cancellationToken).ConfigureAwait(false);
        if (saved.IsError || !saved.Value.Binding.Disabled)
        {
            return saved;
        }

        // Re-adding a previously removed (disabled) binding reactivates it cleanly.
        var waited = await progress.WaitFor(saved.Value.Sequence, _reEnableWait, cancellationToken).ConfigureAwait(false);
        if (waited.IsError)
        {
            return waited.Error;
        }

        return await bindings.SetState(
            new SetBoardBindingStateRequest(saved.Value.Binding.Board.Value, saved.Value.Binding.Id.Value, Paused: false, Disabled: false),
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Error?> Refusal(SaveBoardBindingRequest request, CallerContext caller, CancellationToken cancellationToken)
    {
        if (OwnerCaller.IsPerson(caller))
        {
            return null;
        }

        if (PersonOnlyPart(request) is { } part)
        {
            return part;
        }

        // why: an agent that may rewrite the rule could take away the check its own work has to pass
        var column = request.Column?.Trim();
        var pinned = await bindings.Pins(
            request.Board,
            b => b is { Disabled: false, Skills: not null } && string.Equals(b.Column, column, StringComparison.OrdinalIgnoreCase),
            cancellationToken).ConfigureAwait(false);
        return pinned.IsError ? pinned.Error
            : pinned.Value ? SindriErrors.AuthRefused.With("this column's rule runs a workflow, so only a person changes it; nothing was saved "
                + "(fix: propose the change to the owner)")
            : null;
    }

    private static Error? PersonOnlyPart(SaveBoardBindingRequest request)
    {
        if (request.PinsWorkflow)
        {
            return SindriErrors.AuthRefused.With("only a person makes or changes a rule that runs a workflow; nothing was saved (fix: propose "
                + "the rule to the owner)");
        }

        // why: the agent follows guidance as an instruction, so an agent must not write it (issue 6858)
        if (request.Guidance is not null)
        {
            return SindriErrors.AuthRefused.With("only a person writes a column's guidance; nothing was saved (fix: propose the words to the owner)");
        }

        // why: scoped memory facts enter the card agent's brief, so only a person chooses which memories a column recalls
        return request.MemoryNames is not null || request.MemoryLimit is not null || request.ClearMemoryNames
            ? SindriErrors.AuthRefused.With("only a person configures a column's memories; nothing was saved (fix: propose the memory names to the owner)")
            : null;
    }
}
