using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Posts a status update on a Linear project with the owner's write key (boards spec D5, #4980), in this order: the caller check (SND-AUTH-002 for neither a person nor an agent session); the client id and the project (SND-CLI-003); a url's id is read as the project's own id
/// (SND-LINEAR-005); then Context posts it with the client id and stores the row Linear answered with. An update Linear took is 'applied' even when its ledger event failed: the answer then carries that error's code as its warning. A write Linear never confirmed is SND-LINEAR-011 with the client id to retry with.
/// </summary>
/// <param name="callers">The current caller.</param>
/// <param name="scopes">The owner's scope.</param>
/// <param name="engine">Context's Linear project writes.</param>
/// <param name="recorder">Records the write.</param>
internal sealed class PostLinearProjectUpdateService(ICallerContextAccessor callers, LinearScopes scopes, IContextLinearProjectWrites engine, ILinearWriteRecorder recorder)
    : IService<PostLinearProjectUpdateRequest, PostLinearProjectUpdateResponse>
{
    public async ValueTask<Result<PostLinearProjectUpdateResponse>> Handle(PostLinearProjectUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPaired(callers, "Posting a Linear project update") is { } refused)
        {
            return refused;
        }

        var client = LinearClientId.Parse(request.ClientId);
        if (client.IsError)
        {
            return SindriErrors.InvalidInput.With(client.Error.Message);
        }

        var scope = await scopes.Write(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var project = await ProjectId(request.Project, scope.Value, cancellationToken).ConfigureAwait(false);
        if (project.IsError)
        {
            return LinearWriteFailures.Of(project.Error);
        }

        var draft = new LinearProjectUpdateDraft(request.Health, request.Body, client.Value);
        var sent = await engine.PostProjectUpdate(project.Value, draft, scope.Value, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? LinearWriteFailures.Of(sent.Error) : await Outcome(sent.Value, client.Value).ConfigureAwait(false);
    }

    // why: Context reads the project itself before it posts, so only the id at the end of a url costs a read here
    private async ValueTask<Result<ExternalId>> ProjectId(string asked, ContextScope scope, CancellationToken cancellationToken)
    {
        if (!ExternalId.TryFrom(asked, out var id))
        {
            return SindriErrors.InvalidInput.With("the project is its Linear id, or the id at the end of its url");
        }

        if (Guid.TryParseExact(asked, "D", out _))
        {
            return id;
        }

        var live = await engine.LiveProject(id, scope, cancellationToken).ConfigureAwait(false);
        return live.IsError ? live.Error : live.Value.Id;
    }

    private async ValueTask<Result<PostLinearProjectUpdateResponse>> Outcome(LinearProjectWriteOutcome outcome, LinearClientId client)
    {
        if (outcome is not LinearProjectUpdatePosted posted)
        {
            return LinearWriteFailures.NoAnswer($"Linear didn't confirm the project update (fix: retry with the client id {client.Value}; the same one never posts it twice)", client.Value);
        }

        var row = posted.Update;
        var key = LinearProjectWriteView.KeyPrefix + row.ProjectId.Value;
        // why: Linear has the write, so an error here would have the caller send it again; and a caller that hangs up must not cancel the record of it
        var failed = await recorder.RecordProject(new LinearProjectWrite(EventTypes.LinearProjectUpdatePosted, key, client.Value, Fields: null), CancellationToken.None).ConfigureAwait(false);
        return new PostLinearProjectUpdateResponse(
            "applied", client.Value, key, new LinearProjectUpdateView(row.Id.Value, row.Health, row.Body, row.AuthorId.Value, row.CreatedAt), posted.FoundOnReread,
            posted.Stored ? failed?.Code : LinearHubErrors.NotStored.Code);
    }
}
