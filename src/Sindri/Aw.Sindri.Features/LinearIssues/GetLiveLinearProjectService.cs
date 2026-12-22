using Aw.Context.Core.Facade;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Reads one Linear project live as the owner (#5489), in this order: the caller check (a person or an agent session, SND-AUTH-002 for anyone else, before anything is read); the project (SND-CLI-003); Linear's live read (SND-LINEAR-005 when Linear has none in the
/// profile's teams). 'sindri linear project edit' sends these values as the opened ones, so the edit's conflict check compares Linear with Linear and never with Sindri's stored copy.
/// The answer is Linear's own text, which the ingest clean never saw: an agent session gets it too, because a session may run every command (#5765), and the route fences it.
/// </summary>
/// <param name="callers">The current caller.</param>
/// <param name="scopes">The owner's scope.</param>
/// <param name="engine">Context's Linear project reads and writes.</param>
internal sealed class GetLiveLinearProjectService(ICallerContextAccessor callers, LinearScopes scopes, IContextLinearProjectWrites engine) : IService<GetLiveLinearProjectRequest, LinearProjectWriteView>
{
    public async ValueTask<Result<LinearProjectWriteView>> Handle(GetLiveLinearProjectRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Reading a Linear project live") is { } refused)
        {
            return refused;
        }

        if (!ExternalId.TryFrom(request.Project, out var project))
        {
            return SindriErrors.InvalidInput.With("the project is its Linear id, or the id at the end of its url");
        }

        var scope = await scopes.Write(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var live = await engine.LiveProject(project, scope.Value, cancellationToken).ConfigureAwait(false);
        return live.IsError ? LinearWriteFailures.Of(live.Error) : LinearProjectWriteView.Of(live.Value);
    }
}
