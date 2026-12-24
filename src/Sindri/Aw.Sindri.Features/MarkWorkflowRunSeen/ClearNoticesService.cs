using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.MarkWorkflowRunSeen;

/// <summary>Clears the notes a person saw, each run with the same ledger event as dismissing one, so a views rebuild clears them again.</summary>
/// <param name="callers">The current caller.</param>
/// <param name="notes">Clears the notes.</param>
internal sealed class ClearNoticesService(ICallerContextAccessor callers, WorkflowRunNotes notes) : IService<ClearNoticesRequest, ClearNoticesResponse>
{
    public async ValueTask<Result<ClearNoticesResponse>> Handle(ClearNoticesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.Human or CallerClass.Session or CallerClass.Service } caller)
        {
            return SindriErrors.AuthRefused.With("Clearing notes is for a person or an agent session");
        }

        if (request.Notices is null)
        {
            return SindriErrors.InvalidInput.With("name the notes to clear ('notices')");
        }

        var cleared = await notes.ClearShown(request.Notices, caller.Actor, cancellationToken).ConfigureAwait(false);
        return cleared.IsError ? cleared.Error : new ClearNoticesResponse(cleared.Value);
    }
}
