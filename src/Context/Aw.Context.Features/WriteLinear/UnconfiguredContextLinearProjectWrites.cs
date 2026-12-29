using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Features.WriteLinear;

/// <summary>The Linear project writes of a host that wired none: a session is refused first (SND-CONTEXT-020, as the real writes do), then every call says the store can't answer (SND-CONTEXT-004) and sends nothing.</summary>
internal sealed class UnconfiguredContextLinearProjectWrites : IContextLinearProjectWrites
{
    /// <inheritdoc />
    public ValueTask<Result<LinearProjectView>> LiveProject(ExternalId projectId, ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Unwired<LinearProjectView>(scope));

    /// <inheritdoc />
    public ValueTask<Result<LinearTeamProjects>> TeamProjects(string team, ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Unwired<LinearTeamProjects>(scope));

    /// <inheritdoc />
    public Result<LinearProjectView> AsStored(LinearProjectView live, ContextScope scope) => Unwired<LinearProjectView>(scope);

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectWriteOutcome>> CreateProject(LinearProjectDraft draft, LinearClientId clientId, ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Unwired<LinearProjectWriteOutcome>(scope));

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectWriteOutcome>> ChangeProject(ExternalId projectId, LinearProjectChange change, ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Unwired<LinearProjectWriteOutcome>(scope));

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectWriteOutcome>> PostProjectUpdate(ExternalId projectId, LinearProjectUpdateDraft update, ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Unwired<LinearProjectWriteOutcome>(scope));

    private static Result<T> Unwired<T>(ContextScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.Caller.Kind == ContextCallerKind.Session
            ? ContextErrors.SessionsDisabled.With("Linear writes are the owner's, not an agent session's")
            : ContextErrors.StoreUnavailable.With("no Linear write client is wired in this host (fix: add Aw.Context.Infrastructure's registration)");
    }
}
